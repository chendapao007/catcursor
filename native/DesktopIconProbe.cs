// Read-only desktop icon hit probe for the native black cat overlay.
// Only inspects the Windows desktop SysListView32 (Progman/WorkerW -> SHELLDLL_DefView -> SysListView32)
// on left mouse-down; never modifies, moves, opens, or blocks shortcuts or files.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace CatCursorLite
{
    struct IconHitInfo
    {
        public bool Hit;
        public Rectangle IconRect;
        public Rectangle TileRect;
        public Point GrabOffset;
        public bool IsRecycleBin;
        public bool HasRecycleBin;
        public Rectangle RecycleRect;
    }

    static class DesktopIconProbe
    {
        const uint LVM_GETITEMCOUNT = 0x1004;
        const uint LVM_GETNEXTITEM = 0x100C;
        const uint LVM_GETITEMRECT = 0x100E;
        const uint LVM_HITTEST = 0x1012;
        const uint LVM_GETITEMTEXTW = 0x1073;
        const uint LVNI_SELECTED = 0x0002;
        const uint LVIR_BOUNDS = 0;
        const uint LVIR_ICON = 1;
        const uint LVIF_TEXT = 1;
        const uint LVHT_ONITEM = 0x0E; // LVHT_ONITEMICON | LVHT_ONITEMLABEL | LVHT_ONITEMSTATEICON
        const int MaxIcons = 240;
        const int MaxTextChars = 96;
        const uint MsgTimeoutMs = 30;
        const double FallbackBudgetMs = 28.0;
        const double TotalBudgetMs = 40.0;
        const double RecycleCacheSeconds = 3.0;

        static IntPtr cachedLv;
        static int cachedRecycleIndex = -1;
        static bool cachedHasRecycle;
        static Rectangle cachedRecycleRect;
        static long cachedRecycleTicks;

        const uint PROCESS_VM_OPERATION = 0x0008;
        const uint PROCESS_VM_READ = 0x0010;
        const uint PROCESS_VM_WRITE = 0x0020;
        const uint MEM_COMMIT = 0x1000;
        const uint MEM_RESERVE = 0x2000;
        const uint MEM_RELEASE = 0x8000;
        const uint PAGE_READWRITE = 0x04;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string className, string windowName);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetClassName(IntPtr hwnd, StringBuilder name, int count);
        [DllImport("user32.dll")]
        static extern IntPtr GetParent(IntPtr hwnd);
        [DllImport("user32.dll")]
        static extern IntPtr GetTopWindow(IntPtr hwnd);
        [DllImport("user32.dll")]
        static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
        [DllImport("dwmapi.dll")]
        static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int val, int size);
        [DllImport("user32.dll")]
        static extern bool ScreenToClient(IntPtr hwnd, ref Native.POINT pt);
        [DllImport("user32.dll")]
        static extern bool ClientToScreen(IntPtr hwnd, ref Native.POINT pt);
        [DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr VirtualAllocEx(IntPtr process, IntPtr address, UIntPtr size, uint type, uint protect);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool VirtualFreeEx(IntPtr process, IntPtr address, UIntPtr size, uint freeType);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool WriteProcessMemory(IntPtr process, IntPtr baseAddr, byte[] buffer, UIntPtr size, out UIntPtr written);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool ReadProcessMemory(IntPtr process, IntPtr baseAddr, byte[] buffer, UIntPtr size, out UIntPtr read);
        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr handle);

        internal static bool IsDesktopListViewChain(string childClass, string parentClass, string rootClass)
        {
            if (rootClass != "Progman" && rootClass != "WorkerW") return false;
            if (childClass == "SysListView32") return parentClass == "SHELLDLL_DefView";
            return childClass == "SHELLDLL_DefView" && (parentClass == "Progman" || parentClass == "WorkerW");
        }

        internal static bool IsRecycleName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string s = name.Trim();
            return s.IndexOf("回收站", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   s.IndexOf("recycle bin", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static string ClassOf(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return "";
            StringBuilder sb = new StringBuilder(64);
            return GetClassName(hwnd, sb, sb.Capacity) > 0 ? sb.ToString() : "";
        }

        public static bool HitTest(int x, int y)
        {
            IconHitInfo info;
            return HitTest(x, y, out info, IntPtr.Zero, false);
        }

        public static bool HitTest(int x, int y, out IconHitInfo info)
        {
            return HitTest(x, y, out info, IntPtr.Zero, false);
        }

        static IntPtr FindDesktopListView(out IntPtr desktopRoot)
        {
            desktopRoot = IntPtr.Zero;
            IntPtr progman = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Progman", null);
            if (progman != IntPtr.Zero) {
                IntPtr defView = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (defView != IntPtr.Zero) {
                    IntPtr lv = FindWindowEx(defView, IntPtr.Zero, "SysListView32", null);
                    if (lv != IntPtr.Zero) { desktopRoot = progman; return lv; }
                }
            }
            IntPtr worker = IntPtr.Zero;
            for (int i = 0; i < 64; i++) {
                worker = FindWindowEx(IntPtr.Zero, worker, "WorkerW", null);
                if (worker == IntPtr.Zero) break;
                IntPtr defView = FindWindowEx(worker, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (defView != IntPtr.Zero) {
                    IntPtr lv = FindWindowEx(defView, IntPtr.Zero, "SysListView32", null);
                    if (lv != IntPtr.Zero) { desktopRoot = worker; return lv; }
                }
            }
            return IntPtr.Zero;
        }

        static bool IsPointUncoveredOnDesktop(int x, int y, IntPtr desktopRoot, IntPtr ownHwnd)
        {
            const uint GW_HWNDNEXT = 2;
            const int DWMWA_CLOAKED = 14;
            IntPtr w = GetTopWindow(IntPtr.Zero);
            for (int step = 0; step < 2048 && w != IntPtr.Zero; step++, w = GetWindow(w, GW_HWNDNEXT)) {
                if (w == desktopRoot) return true;
                if (w == ownHwnd) continue;
                if (!Native.IsWindowVisible(w) || Native.IsIconic(w)) continue;
                int ex = Native.GetWindowLong(w, Native.GWL_EXSTYLE);
                if ((ex & Native.WS_EX_TRANSPARENT) != 0) continue;
                string cls = ClassOf(w);
                if (cls == "tooltips_class32" || cls == "SysDragImage" || cls == "Progman" || cls == "WorkerW") continue;
                int cloaked;
                if (DwmGetWindowAttribute(w, DWMWA_CLOAKED, out cloaked, 4) == 0 && cloaked != 0) continue;
                Native.RECT r;
                if (Native.GetWindowRect(w, out r) && x >= r.Left && x < r.Right && y >= r.Top && y < r.Bottom)
                    return false;
            }
            return false;
        }

        public static bool HitTest(int x, int y, out IconHitInfo info, IntPtr ownHwnd, bool allowDragFallback)
        {
            info = new IconHitInfo();
            try {
                Native.POINT pt = new Native.POINT { X = x, Y = y };
                IntPtr hwnd = Native.WindowFromPoint(pt);
                if (hwnd == IntPtr.Zero) return false;
                IntPtr parent = GetParent(hwnd);
                IntPtr root = Native.GetAncestor(hwnd, Native.GA_ROOT);
                if (root == IntPtr.Zero) root = parent;
                string childCls = ClassOf(hwnd);
                IntPtr lv = IntPtr.Zero;
                if (IsDesktopListViewChain(childCls, ClassOf(parent), ClassOf(root))) {
                    lv = childCls == "SysListView32" ? hwnd : FindWindowEx(hwnd, IntPtr.Zero, "SysListView32", null);
                } else if (childCls == "tooltips_class32" || childCls == "SysDragImage" || allowDragFallback) {
                    // Hovering an icon infotip tooltip or Explorer's ghost drag image still sits over the desktop.
                    // Only resolve through to the desktop ListView when same Explorer PID (or late retry) AND
                    // no normal visible app window covers (x, y).
                    IntPtr deskRoot;
                    IntPtr deskLv = FindDesktopListView(out deskRoot);
                    if (deskLv != IntPtr.Zero && deskRoot != IntPtr.Zero) {
                        uint hitPid, deskPid;
                        GetWindowThreadProcessId(hwnd, out hitPid);
                        GetWindowThreadProcessId(deskLv, out deskPid);
                        bool okOwner = (hitPid != 0 && hitPid == deskPid) || childCls == "tooltips_class32" || childCls == "SysDragImage";
                        if (okOwner && IsPointUncoveredOnDesktop(x, y, deskRoot, ownHwnd))
                            lv = deskLv;
                    }
                }
                if (lv == IntPtr.Zero) return false;

                Native.POINT client = pt;
                if (!ScreenToClient(lv, ref client)) return false;

                uint pid;
                GetWindowThreadProcessId(lv, out pid);
                if (pid == 0) return false;

                IntPtr proc = OpenProcess(PROCESS_VM_OPERATION | PROCESS_VM_READ | PROCESS_VM_WRITE, false, pid);
                if (proc == IntPtr.Zero) return false;

                IntPtr remote = VirtualAllocEx(proc, IntPtr.Zero, (UIntPtr)1024, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
                if (remote == IntPtr.Zero) { CloseHandle(proc); return false; }

                bool anyTimedOut = false;
                try {
                    long startTicks = Stopwatch.GetTimestamp();
                    double ticksPerMs = Stopwatch.Frequency / 1000.0;
                    IntPtr remoteRect = new IntPtr(remote.ToInt64() + 128);
                    IntPtr remoteText = new IntPtr(remote.ToInt64() + 256);
                    byte[] buf = new byte[24];
                    byte[] rectBuf = new byte[16];
                    byte[] textBuf = new byte[MaxTextChars * 2];
                    UIntPtr io;
                    int hitItem = -1;
                    bool timedOut = false;

                    // 1) Fast path: LVM_HITTEST directly on icon or label.
                    WriteInt32(buf, 0, client.X);
                    WriteInt32(buf, 4, client.Y);
                    if (WriteProcessMemory(proc, remote, buf, (UIntPtr)24, out io)) {
                        IntPtr res;
                        if (Native.SendMessageTimeout(lv, LVM_HITTEST, IntPtr.Zero, remote,
                            Native.SMTO_ABORTIFHUNG | Native.SMTO_BLOCK, MsgTimeoutMs, out res) == IntPtr.Zero) {
                            anyTimedOut = true;
                            return false;
                        }
                        if (ReadProcessMemory(proc, remote, buf, (UIntPtr)16, out io)) {
                            uint flags = BitConverter.ToUInt32(buf, 8);
                            int item = BitConverter.ToInt32(buf, 12);
                            if (item >= 0 && (flags & LVHT_ONITEM) != 0) hitItem = item;
                        }
                    }

                    IntPtr countRes;
                    int count = 0;
                    if (Native.SendMessageTimeout(lv, LVM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero,
                        Native.SMTO_ABORTIFHUNG | Native.SMTO_BLOCK, MsgTimeoutMs, out countRes) == IntPtr.Zero) {
                        return false;
                    }
                    count = Math.Min(MaxIcons, Math.Max(0, (int)countRes.ToInt64()));

                    // 2a) O(1) selected-item fast check: if the user clicked tile padding on a selected
                    //     icon (or on late-drag retry after Explorer selected it), find it immediately!
                    if (hitItem < 0 && count > 0) {
                        IntPtr selRes;
                        if (Native.SendMessageTimeout(lv, LVM_GETNEXTITEM, new IntPtr(-1), new IntPtr((int)LVNI_SELECTED),
                            Native.SMTO_ABORTIFHUNG | Native.SMTO_BLOCK, MsgTimeoutMs, out selRes) != IntPtr.Zero) {
                            int selIdx = (int)selRes.ToInt64();
                            if (selIdx >= 0 && selIdx < count) {
                                Rectangle selBounds;
                                if (ReadClientRect(lv, proc, remoteRect, rectBuf, selIdx, LVIR_BOUNDS, out selBounds, out timedOut)) {
                                    Rectangle inflated = Rectangle.Inflate(selBounds, 6, 6);
                                    if (inflated.Contains(client.X, client.Y)) hitItem = selIdx;
                                } else if (timedOut) anyTimedOut = true;
                            }
                        }
                    }

                    // 2b) Fallback: check full tile bounds (LVIR_BOUNDS) for clicks in tile padding,
                    //     strictly time-bounded and aborting immediately on any Explorer timeout.
                    if (hitItem < 0 && !timedOut) {
                        for (int i = 0; i < count; i++) {
                            if ((Stopwatch.GetTimestamp() - startTicks) / ticksPerMs >= FallbackBudgetMs) break;
                            Rectangle bounds;
                            if (!ReadClientRect(lv, proc, remoteRect, rectBuf, i, LVIR_BOUNDS, out bounds, out timedOut)) {
                                if (timedOut) { anyTimedOut = true; return false; }
                                continue;
                            }
                            if (bounds.Contains(client.X, client.Y)) { hitItem = i; break; }
                        }
                    }
                    if (hitItem < 0) return false;

                    Rectangle iconClient, tileClient = Rectangle.Empty;
                    bool gotIcon = ReadClientRect(lv, proc, remoteRect, rectBuf, hitItem, LVIR_ICON, out iconClient, out timedOut);
                    if (timedOut) anyTimedOut = true;
                    bool gotTile = !timedOut && ReadClientRect(lv, proc, remoteRect, rectBuf, hitItem, LVIR_BOUNDS, out tileClient, out timedOut);
                    if (timedOut) anyTimedOut = true;
                    if (!gotIcon && !gotTile) {
                        iconClient = tileClient = new Rectangle(client.X - 32, client.Y - 32, 64, 64);
                    } else if (!gotIcon) {
                        iconClient = tileClient;
                    } else if (!gotTile) {
                        tileClient = iconClient;
                    }

                    Rectangle iconScreen = ToScreenRect(lv, iconClient);
                    Rectangle tileScreen = ToScreenRect(lv, tileClient);
                    int hw = Math.Max(20, Math.Min(64, tileScreen.Width / 2));
                    int hh = Math.Max(20, Math.Min(64, tileScreen.Height / 2));
                    int cx = tileScreen.Left + tileScreen.Width / 2;
                    int cy = tileScreen.Top + tileScreen.Height / 2;
                    info.Hit = true;
                    info.IconRect = iconScreen;
                    info.TileRect = tileScreen;
                    info.GrabOffset = new Point(
                        Math.Max(-hw, Math.Min(hw, x - cx)),
                        Math.Max(-hh, Math.Min(hh, y - cy)));

                    // 3) Read-only pass to locate the Recycle Bin icon for drag-near-trash reaction,
                    //    reusing a short-lived cache to keep repeated icon clicks sub-millisecond.
                    bool is64 = IntPtr.Size == 8;
                    byte[] itemBuf = new byte[is64 ? 88 : 60];
                    WriteInt32(itemBuf, 0, (int)LVIF_TEXT);
                    if (is64) {
                        WriteInt64(itemBuf, 24, remoteText.ToInt64());
                        WriteInt32(itemBuf, 32, MaxTextChars);
                    } else {
                        WriteInt32(itemBuf, 20, remoteText.ToInt32());
                        WriteInt32(itemBuf, 24, MaxTextChars);
                    }
                    string hitName = ReadItemText(lv, proc, remote, remoteText, itemBuf, textBuf, hitItem, out timedOut);
                    if (timedOut) anyTimedOut = true;
                    info.IsRecycleBin = IsRecycleName(hitName);
                    if (info.IsRecycleBin) {
                        // Invalidate cache if the user grabs/moves the Recycle Bin itself.
                        cachedLv = IntPtr.Zero;
                    } else if (!timedOut) {
                        long nowTicks = Stopwatch.GetTimestamp();
                        bool cacheFresh = lv == cachedLv &&
                            (nowTicks - cachedRecycleTicks) < (long)(RecycleCacheSeconds * Stopwatch.Frequency);
                        if (cacheFresh) {
                            if (cachedHasRecycle && cachedRecycleIndex != hitItem) {
                                info.HasRecycleBin = true;
                                info.RecycleRect = cachedRecycleRect;
                            }
                        } else {
                            bool complete = true;
                            int foundIdx = -1;
                            Rectangle foundRect = Rectangle.Empty;
                            for (int i = 0; i < count; i++) {
                                if (i == hitItem) continue;
                                if ((Stopwatch.GetTimestamp() - startTicks) / ticksPerMs >= TotalBudgetMs) {
                                    complete = false;
                                    break;
                                }
                                string text = ReadItemText(lv, proc, remote, remoteText, itemBuf, textBuf, i, out timedOut);
                                if (timedOut) { anyTimedOut = true; complete = false; break; }
                                if (!IsRecycleName(text)) continue;
                                Rectangle rc;
                                bool gotRc = ReadClientRect(lv, proc, remoteRect, rectBuf, i, LVIR_ICON, out rc, out timedOut);
                                if (timedOut) anyTimedOut = true;
                                if (!gotRc && !timedOut) {
                                    gotRc = ReadClientRect(lv, proc, remoteRect, rectBuf, i, LVIR_BOUNDS, out rc, out timedOut);
                                    if (timedOut) anyTimedOut = true;
                                }
                                if (gotRc) {
                                    foundIdx = i;
                                    foundRect = ToScreenRect(lv, rc);
                                    info.HasRecycleBin = true;
                                    info.RecycleRect = foundRect;
                                }
                                break;
                            }
                            if (complete) {
                                cachedLv = lv;
                                cachedRecycleIndex = foundIdx;
                                cachedHasRecycle = foundIdx >= 0;
                                cachedRecycleRect = foundRect;
                                cachedRecycleTicks = Stopwatch.GetTimestamp();
                            }
                        }
                    }
                    return true;
                } finally {
                    // Never free remote memory if SendMessageTimeout timed out, because explorer.exe
                    // may still process the queued message and dereference it (avoid 0xC0000005 UAF).
                    if (!anyTimedOut) VirtualFreeEx(proc, remote, UIntPtr.Zero, MEM_RELEASE);
                    CloseHandle(proc);
                }
            } catch {
                info = new IconHitInfo();
                return false;
            }
        }

        static bool ReadClientRect(IntPtr lv, IntPtr proc, IntPtr remoteRect, byte[] rectBuf, int index, uint part, out Rectangle rect, out bool timedOut)
        {
            rect = Rectangle.Empty;
            timedOut = false;
            Array.Clear(rectBuf, 0, 16);
            WriteInt32(rectBuf, 0, (int)part);
            UIntPtr io;
            if (!WriteProcessMemory(proc, remoteRect, rectBuf, (UIntPtr)16, out io)) return false;
            IntPtr ok;
            if (Native.SendMessageTimeout(lv, LVM_GETITEMRECT, new IntPtr(index), remoteRect,
                Native.SMTO_ABORTIFHUNG | Native.SMTO_BLOCK, MsgTimeoutMs, out ok) == IntPtr.Zero) {
                timedOut = true;
                return false;
            }
            if (ok == IntPtr.Zero) return false;
            if (!ReadProcessMemory(proc, remoteRect, rectBuf, (UIntPtr)16, out io)) return false;
            int left = BitConverter.ToInt32(rectBuf, 0);
            int top = BitConverter.ToInt32(rectBuf, 4);
            int right = BitConverter.ToInt32(rectBuf, 8);
            int bottom = BitConverter.ToInt32(rectBuf, 12);
            if (right <= left || bottom <= top) return false;
            rect = new Rectangle(left, top, right - left, bottom - top);
            return true;
        }

        static Rectangle ToScreenRect(IntPtr lv, Rectangle client)
        {
            Native.POINT tl = new Native.POINT { X = client.Left, Y = client.Top };
            Native.POINT br = new Native.POINT { X = client.Right, Y = client.Bottom };
            if (!ClientToScreen(lv, ref tl) || !ClientToScreen(lv, ref br)) return client;
            return new Rectangle(tl.X, tl.Y, Math.Max(1, br.X - tl.X), Math.Max(1, br.Y - tl.Y));
        }

        static string ReadItemText(IntPtr lv, IntPtr proc, IntPtr remoteItem, IntPtr remoteText, byte[] itemBuf, byte[] textBuf, int index, out bool timedOut)
        {
            timedOut = false;
            WriteInt32(itemBuf, 4, index);
            UIntPtr io;
            if (!WriteProcessMemory(proc, remoteItem, itemBuf, (UIntPtr)itemBuf.Length, out io)) return "";
            IntPtr lenRes;
            if (Native.SendMessageTimeout(lv, LVM_GETITEMTEXTW, new IntPtr(index), remoteItem,
                Native.SMTO_ABORTIFHUNG | Native.SMTO_BLOCK, MsgTimeoutMs, out lenRes) == IntPtr.Zero) {
                timedOut = true;
                return "";
            }
            int chars = (int)lenRes.ToInt64();
            if (chars <= 0) return "";
            if (chars > MaxTextChars) chars = MaxTextChars;
            if (!ReadProcessMemory(proc, remoteText, textBuf, (UIntPtr)(chars * 2), out io)) return "";
            return Encoding.Unicode.GetString(textBuf, 0, chars * 2).TrimEnd('\0');
        }

        static void WriteInt32(byte[] buf, int offset, int value)
        {
            buf[offset] = (byte)(value & 0xFF);
            buf[offset + 1] = (byte)((value >> 8) & 0xFF);
            buf[offset + 2] = (byte)((value >> 16) & 0xFF);
            buf[offset + 3] = (byte)((value >> 24) & 0xFF);
        }

        static void WriteInt64(byte[] buf, int offset, long value)
        {
            for (int i = 0; i < 8; i++) buf[offset + i] = (byte)((value >> (i * 8)) & 0xFF);
        }
    }
}
