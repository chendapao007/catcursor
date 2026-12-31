// Cat cursor Lite - Win32 interop: cursor hiding, raw mouse input, window helpers.
using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CatCursorLite
{
    static class Native
    {
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_LAYERED = 0x00080000;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        public const int GWL_EXSTYLE = -20;

        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_SHOWWINDOW = 0x0040;
        public const uint SWP_NOOWNERZORDER = 0x0200;

        public const int SW_HIDE = 0;
        public const int SW_SHOWNOACTIVATE = 4;

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool GetCursorPos(out POINT lpPoint);
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")]
        public static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")]
        public static extern int GetWindowLong(IntPtr hwnd, int nIndex);
        [DllImport("user32.dll")]
        public static extern int SetWindowLong(IntPtr hwnd, int nIndex, int dwNewLong);
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")]
        public static extern IntPtr WindowFromPoint(POINT pt);

        // ---- window / hit-test helpers (window-resize "tug" detection) ----
        public const int GWL_STYLE = -16;
        public const int WS_THICKFRAME = 0x00040000;
        public const int WS_MAXIMIZE = 0x01000000;
        public const uint WM_NCHITTEST = 0x0084;
        public const uint GA_ROOT = 2;
        public const uint SMTO_BLOCK = 0x0001;
        public const uint SMTO_ABORTIFHUNG = 0x0002;

        [DllImport("user32.dll")]
        public static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);
        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);
        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

        // ---- system cursor hiding (same technique as the Electron helper) ----
        public const uint SPI_SETCURSORS = 0x0057;
        public const uint SPIF_SENDCHANGE = 0x02;

        // OCR_SIZE* use the directional cat artwork in CatCursor instead.
        public static readonly uint[] DotCursorIds = new uint[] {
            32512, // OCR_NORMAL
            32513, // OCR_IBEAM
            32514, // OCR_WAIT
            32515, // OCR_CROSS
            32516, // OCR_UP
            32648, // OCR_NO
            32649, // OCR_HAND
            32650, // OCR_APPSTARTING
            32651  // OCR_HELP
        };

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetSystemCursor(IntPtr hcur, uint id);
        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr CreateCursor(IntPtr instance, int hotX, int hotY, int width, int height, byte[] andMask, byte[] xorMask);
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SystemParametersInfo(uint uiAction, uint uiParam, IntPtr pvParam, uint fWinIni);
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool DestroyCursor(IntPtr hCursor);
        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr CopyImage(IntPtr image, uint type, int x, int y, uint flags);
    }

    /// <summary>Temporary Win32 cursor artwork, shared by the two desktop clients.</summary>
    static class CursorHider
    {
        static bool hidden;
        static uint pressedId;
        static int lastPressTick;
        static bool hasPressTick;
        static string currentCoat = "black";
        static readonly object gate = new object();
        static readonly System.Collections.Generic.Dictionary<ulong, IntPtr> cache =
            new System.Collections.Generic.Dictionary<ulong, IntPtr>();

        public static bool IsHidden { get { return hidden; } }
        public static bool IsPressed { get { lock (gate) { return pressedId != 0; } } }
        public static string Coat { get { lock (gate) { return currentCoat; } } }

        public static bool SetCoat(string coat)
        {
            string next = string.IsNullOrEmpty(coat) ? "black" : coat;
            lock (gate)
            {
                if (currentCoat == next) return true;
                currentCoat = next;
                ClearCache();
                pressedId = 0;
                if (!hidden) return true;
                bool ok = true;
                foreach (uint id in CatCursor.Theme)
                    if (!ApplyCat(id, false)) ok = false;
                return ok;
            }
        }

        static IntPtr MakeDotCursor()
        {
            // Draw the dot in the cursor plane so no window has to follow the hit point.
            byte[] andMask = new byte[128], xorMask = new byte[128];
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    int d = (x - 16) * (x - 16) + (y - 16) * (y - 16);
                    int i = y * 4 + x / 8;
                    byte bit = (byte)(128 >> (x % 8));
                    if (d > 64) andMask[i] |= bit;
                    else if (d > 25) xorMask[i] |= bit;
                }
            return Native.CreateCursor(IntPtr.Zero, 16, 16, 32, 32, andMask, xorMask);
        }

        static void ClearCache()
        {
            foreach (IntPtr h in cache.Values)
                if (h != IntPtr.Zero) Native.DestroyCursor(h);
            cache.Clear();
        }

        static IntPtr CloneCached(uint id, bool pressed)
        {
            ulong key = ((ulong)id << 1) | (pressed ? 1UL : 0UL);
            IntPtr template;
            if (!cache.TryGetValue(key, out template) || template == IntPtr.Zero)
            {
                template = CatCursor.Create(id, pressed, currentCoat);
                if (template == IntPtr.Zero) return IntPtr.Zero;
                cache[key] = template;
            }
            return Native.CopyImage(template, 2 /* IMAGE_CURSOR */, 0, 0, 0);
        }

        static bool ApplyCat(uint id, bool pressed)
        {
            IntPtr h = IntPtr.Zero;
            try
            {
                h = CloneCached(id, pressed);
                if (h == IntPtr.Zero || !Native.SetSystemCursor(h, id)) return false;
                h = IntPtr.Zero; // SetSystemCursor consumed the private cursor.
                return true;
            }
            catch (System.Runtime.InteropServices.ExternalException) { return false; }
            finally { if (h != IntPtr.Zero) Native.DestroyCursor(h); }
        }

        // Change only the active resize slot on button transitions, never on mouse move.
        // Cached templates avoid rebuilding GDI+ bitmaps or stalling WM_INPUT on rapid edge clicks.
        public static void SetPressed(bool down)
        {
            lock (gate)
            {
                if (!hidden) return;
                if (!down)
                {
                    if (pressedId != 0 && ApplyCat(pressedId, false)) pressedId = 0;
                    return;
                }
                if (pressedId != 0)
                {
                    if (ApplyCat(pressedId, false)) pressedId = 0;
                    else return;
                }
                int now = Environment.TickCount;
                if (hasPressTick && unchecked(now - lastPressTick) < 90) return;
                uint id = CatCursor.Current();
                if (id != 0 && ApplyCat(id, true))
                {
                    pressedId = id;
                    lastPressTick = now;
                    hasPressTick = true;
                }
            }
        }

        // Leave the user's precision, busy, help and forbidden cursors alone.
        public static bool UseCatTheme()
        {
            lock (gate)
            {
                if (hidden) return true;
                bool complete = false;
                try
                {
                    foreach (uint id in CatCursor.Theme)
                    {
                        if (!ApplyCat(id, false)) return false;
                        hidden = true;
                    }
                    complete = true;
                    return true;
                }
                finally { if (!complete) Show(); }
            }
        }

        /// <summary>Returns number of cursors replaced, or -1 if already hidden.</summary>
        public static int Hide()
        {
            lock (gate)
            {
                if (hidden) return -1;
                int ok = 0;
                foreach (uint id in Native.DotCursorIds)
                {
                    IntPtr h = MakeDotCursor();
                    if (h == IntPtr.Zero) continue;
                    if (Native.SetSystemCursor(h, id)) ok++;
                    else Native.DestroyCursor(h);
                }
                hidden = ok > 0;
                foreach (uint id in CatCursor.Ids)
                    if (ApplyCat(id, false)) { hidden = true; ok++; }
                return ok;
            }
        }

        public static bool Show()
        {
            lock (gate)
            {
                ClearCache();
                if (!hidden) return false;
                pressedId = 0;
                hasPressTick = false;
                bool ok = Native.SystemParametersInfo(Native.SPI_SETCURSORS, 0, IntPtr.Zero, Native.SPIF_SENDCHANGE);
                hidden = !ok;
                return ok;
            }
        }
    }

    // A message-only window receives a copy of mouse input. No hook, capture,
    // suppression of legacy messages, or forwarding to the foreground window.
    sealed class MouseInput : NativeWindow, IDisposable
    {
        const int WM_INPUT = 0x00FF;
        const uint RID_INPUT = 0x10000003, RIDEV_INPUTSINK = 0x100, RIDEV_REMOVE = 1;

        [StructLayout(LayoutKind.Sequential)]
        struct Device
        {
            public ushort page, usage;
            public uint flags;
            public IntPtr target;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct Header
        {
            public uint type, size;
            public IntPtr device, wParam;
        }

        [StructLayout(LayoutKind.Explicit)]
        internal struct RawInputPacket
        {
            [FieldOffset(0)] public Header header;
            // RAWMOUSE at offset 24 (x64 header = 24 bytes; x86 = 16, guard below uses Marshal.OffsetOf).
            [FieldOffset(24)] public ushort flags;
            [FieldOffset(26)] public ushort padding;
            [FieldOffset(28)] public ushort buttons;
            [FieldOffset(30)] public ushort data;
            [FieldOffset(32)] public uint rawButtons;
            [FieldOffset(36)] public int dx;
            [FieldOffset(40)] public int dy;
            [FieldOffset(44)] public uint extra;
            // RAWKEYBOARD union at offset 24.
            [FieldOffset(24)] public ushort kbMakeCode;
            [FieldOffset(26)] public ushort kbFlags;
            [FieldOffset(28)] public ushort kbReserved;
            [FieldOffset(30)] public ushort kbVKey;
            [FieldOffset(32)] public uint kbMessage;
            [FieldOffset(36)] public uint kbExtra;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct Packet
        {
            public Header header;
            // RAWMOUSE has a DWORD-aligned union after usFlags.
            public ushort flags, padding, buttons, data;
            public uint rawButtons;
            public int dx, dy;
            public uint extra;
        }

        static readonly uint headerSize = (uint)Marshal.SizeOf(typeof(Header));
        static readonly uint packetSize = (uint)Marshal.SizeOf(typeof(Packet));
        static readonly uint rawPacketSize = (uint)Marshal.SizeOf(typeof(RawInputPacket));
        static readonly uint keyPacketSize = headerSize + 16;

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool RegisterRawInputDevices([In] Device[] devices, uint count, uint size);
        [DllImport("user32.dll")]
        static extern uint GetRawInputData(IntPtr input, uint command, out RawInputPacket packet, ref uint size, uint header);

        public event Action<string> ButtonDown;
        public event Action Motion;
        public event Action<string> ButtonUp;
        public event Action<int> Wheel;
        public event Action<int> HWheel;
        public event Action<ushort, ushort, bool> KeyDown;
        public event Action<ushort, ushort, bool> KeyUp;

        bool keyboardRegistered;

        bool Register(uint flags, IntPtr target, bool includeKeyboard)
        {
            uint devSize = (uint)Marshal.SizeOf(typeof(Device));
            if (includeKeyboard)
            {
                Device[] both = new Device[]
                {
                    new Device { page = 1, usage = 2, flags = flags, target = target },
                    new Device { page = 1, usage = 6, flags = flags, target = target }
                };
                return RegisterRawInputDevices(both, 2, devSize);
            }
            Device[] mouse = new Device[]
            {
                new Device { page = 1, usage = 2, flags = flags, target = target }
            };
            return RegisterRawInputDevices(mouse, 1, devSize);
        }

        public void Start()
        {
            if (Handle != IntPtr.Zero) return;
            CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); // HWND_MESSAGE
            if (Register(RIDEV_INPUTSINK, Handle, true))
            {
                keyboardRegistered = true;
                return;
            }
            keyboardRegistered = false;
            if (!Register(RIDEV_INPUTSINK, Handle, false))
            {
                int error = Marshal.GetLastWin32Error();
                DestroyHandle();
                throw new System.ComponentModel.Win32Exception(error);
            }
        }

        protected override void WndProc(ref Message m)
        {
            RawInputPacket p = new RawInputPacket();
            uint size = rawPacketSize;
            uint got = 0;
            bool hasInput = m.Msg == WM_INPUT &&
                (got = GetRawInputData(m.LParam, RID_INPUT, out p, ref size, headerSize)) != unchecked((uint)-1) &&
                got > 0;
            base.WndProc(ref m); // DefWindowProc handles foreground input cleanup.
            if (!hasInput) return;
            if (p.header.type == 0 && got >= packetSize)
            {
                if ((p.dx != 0 || p.dy != 0) && Motion != null) Motion();
                if (p.buttons != 0) Dispatch(p.buttons, p.data);
            }
            else if (p.header.type == 1 && got >= keyPacketSize)
            {
                // Ignore synthetic 0xFF prefix packets. Never log or store typed characters.
                if (p.kbVKey == 0xFF) return;
                bool isUp = (p.kbFlags & 0x01) != 0; // RI_KEY_BREAK
                bool isE0 = (p.kbFlags & 0x02) != 0; // RI_KEY_E0
                if (isUp)
                {
                    if (KeyUp != null) KeyUp(p.kbVKey, p.kbMakeCode, isE0);
                }
                else
                {
                    if (KeyDown != null) KeyDown(p.kbVKey, p.kbMakeCode, isE0);
                }
            }
        }

        internal void Dispatch(ushort buttons, ushort data)
        {
            if (ButtonDown != null)
            {
                if ((buttons & 0x01) != 0) ButtonDown("L");
                if ((buttons & 0x04) != 0) ButtonDown("R");
                if ((buttons & 0x10) != 0) ButtonDown("M");
                if ((buttons & 0x40) != 0) ButtonDown("X1");
                if ((buttons & 0x100) != 0) ButtonDown("X2");
            }
            if (ButtonUp != null)
            {
                if ((buttons & 0x02) != 0) ButtonUp("L");
                if ((buttons & 0x08) != 0) ButtonUp("R");
                if ((buttons & 0x20) != 0) ButtonUp("M");
            }
            if ((buttons & 0x400) != 0 && Wheel != null) Wheel(unchecked((short)data));
            if ((buttons & 0x800) != 0 && HWheel != null) HWheel(unchecked((short)data));
        }

        public void Stop()
        {
            if (Handle == IntPtr.Zero) return;
            Register(RIDEV_REMOVE, IntPtr.Zero, keyboardRegistered);
            keyboardRegistered = false;
            DestroyHandle();
        }

        public void Dispose() { Stop(); }
    }
}
