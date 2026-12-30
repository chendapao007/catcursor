using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation;

namespace CatCursorLite
{
    enum ControlKind
    {
        None = 0,
        Input = 1,
        Button = 2,
        Link = 3,
        Slider = 4
    }

    struct ControlHitInfo
    {
        public ControlKind Kind;
        public Rectangle Bounds;
        public bool LargeArea;
        public bool FromUia;
    }

    // Hybrid Win32 + asynchronous MTA UI Automation control detector.
    // - Runs UIA strictly on a low-priority background MTA thread (never blocks 60 FPS rendering).
    // - Privacy-safe by design: CacheRequest reads ONLY ControlType, BoundingRectangle, and IsEnabled
    //   (never reads Name, Value, text contents, or password fields).
    // - Falls back smoothly to zero-cost Win32 class names + system cursor role (IBEAM / HAND)
    //   when an app lacks a UIA tree or runs elevated.
    sealed class ControlProbe : IDisposable
    {
        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        readonly object gate = new object();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly Thread worker;
        volatile bool disposed;

        // Shared request state (written by UI thread, read by worker)
        System.Drawing.Point reqPoint;
        IntPtr reqOwnHwnd;
        double reqScale = 1.0;
        bool reqEnabled;
        int reqVersion;

        // Latest resolved control hit (written by worker, read by UI thread)
        ControlHitInfo latest;

        public ControlProbe()
        {
            worker = new Thread(WorkerLoop) {
                IsBackground = true,
                Name = "CatNative.ControlProbe",
                Priority = ThreadPriority.BelowNormal
            };
            worker.SetApartmentState(ApartmentState.MTA);
            worker.Start();
        }

        public void Submit(System.Drawing.Point pt, IntPtr ownHwnd, double scale, bool enabled)
        {
            if (disposed) return;
            bool shouldWake = false;
            lock (gate) {
                if (!enabled) {
                    reqEnabled = false;
                    latest = new ControlHitInfo();
                    return;
                }
                if (!reqEnabled || Math.Abs(pt.X - reqPoint.X) >= 2 || Math.Abs(pt.Y - reqPoint.Y) >= 2) {
                    reqPoint = pt;
                    reqOwnHwnd = ownHwnd;
                    reqScale = scale > .2 ? scale : 1.0;
                    reqEnabled = true;
                    reqVersion++;
                    shouldWake = true;
                }
            }
            if (shouldWake) wake.Set();
        }

        public ControlHitInfo Latest
        {
            get { lock (gate) { return latest; } }
        }

        public void Clear()
        {
            lock (gate) { latest = new ControlHitInfo(); }
        }

        public void Invalidate()
        {
            if (disposed) return;
            lock (gate) {
                if (!reqEnabled) return;
                reqVersion++;
            }
            wake.Set();
        }

        // Pure, unit-testable classifier combining UIA ControlType ID, Win32 class name, and cursor role.
        // Read-only browser web pages expose UIA ControlType.Document (50030) and must NOT be treated
        // as editable typing fields unless they are writable or actively showing a text I-beam cursor.
        internal static ControlKind Classify(int uiaTypeId, string win32Class, uint cursorRole,
            bool isReadOnly = false, bool hasWritableValue = false)
        {
            // 1. Authoritative UI Automation ControlType IDs (from UIAutomationClient ControlType.Id)
            if (uiaTypeId == 50004) return isReadOnly ? ControlKind.None : ControlKind.Input; // Edit
            if (uiaTypeId == 50030) {
                if (isReadOnly) return ControlKind.None;
                return (hasWritableValue || cursorRole == CatCursor.Text) ? ControlKind.Input : ControlKind.None; // Document
            }
            if (uiaTypeId == 50015) return ControlKind.Slider;                       // Slider
            if (uiaTypeId == 50005 || uiaTypeId == 50019) return ControlKind.Link;   // Hyperlink, TabItem
            if (uiaTypeId == 50000 || uiaTypeId == 50031 || uiaTypeId == 50002 ||
                uiaTypeId == 50013 || uiaTypeId == 50011) return ControlKind.Button; // Button, SplitButton, CheckBox, RadioButton, MenuItem

            // 2. Classic Win32 control class fallback
            if (!string.IsNullOrEmpty(win32Class)) {
                if (win32Class.IndexOf("msctls_trackbar", StringComparison.OrdinalIgnoreCase) >= 0)
                    return ControlKind.Slider;
                if (win32Class.Equals("Edit", StringComparison.OrdinalIgnoreCase) ||
                    win32Class.IndexOf("RichEdit", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    win32Class.Equals("Scintilla", StringComparison.OrdinalIgnoreCase))
                    return isReadOnly ? ControlKind.None : ControlKind.Input;
                if (win32Class.Equals("Button", StringComparison.OrdinalIgnoreCase))
                    return ControlKind.Button;
                if (win32Class.Equals("SysLink", StringComparison.OrdinalIgnoreCase))
                    return ControlKind.Link;
            }

            // 3. System cursor semantic fallback (works even in custom Electron/web/canvas apps!)
            if (cursorRole == CatCursor.Text) return ControlKind.Input;
            if (cursorRole == CatCursor.Link) return ControlKind.Link;
            return ControlKind.None;
        }

        static void ReadValueAccess(AutomationElement el, out bool isReadOnly, out bool hasWritableValue)
        {
            isReadOnly = false;
            hasWritableValue = false;
            try {
                object roVal = el.GetCachedPropertyValue(ValuePattern.IsReadOnlyProperty, true);
                if (roVal is bool) {
                    isReadOnly = (bool)roVal;
                    hasWritableValue = !isReadOnly;
                }
            } catch { }
        }

        static bool IsShellExcluded(IntPtr hwnd, string cls)
        {
            if (string.IsNullOrEmpty(cls)) return false;
            if (cls == "Progman" || cls == "WorkerW" || cls == "SHELLDLL_DefView" ||
                cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd" ||
                cls == "MSTaskListWClass" || cls == "MSTaskSwWClass" ||
                cls == "TrayNotifyWnd" || cls == "NotifyIconOverflowWindow" ||
                cls == "Windows.UI.Core.CoreWindow")
                return true;
            if (cls == "SysListView32") {
                IntPtr root = Native.GetAncestor(hwnd, Native.GA_ROOT);
                if (root != IntPtr.Zero) {
                    var sb = new StringBuilder(64);
                    if (GetClassName(root, sb, sb.Capacity) > 0) {
                        string rcls = sb.ToString();
                        if (rcls == "Progman" || rcls == "WorkerW") return true;
                    }
                }
            }
            return false;
        }

        static bool IsResizeOrCaption(IntPtr hwnd, System.Drawing.Point pt)
        {
            if (hwnd == IntPtr.Zero) return false;
            IntPtr lParam = new IntPtr(((pt.Y & 0xFFFF) << 16) | (pt.X & 0xFFFF));
            IntPtr res;
            IntPtr ok = Native.SendMessageTimeout(hwnd, Native.WM_NCHITTEST, IntPtr.Zero, lParam,
                Native.SMTO_BLOCK | Native.SMTO_ABORTIFHUNG, 18, out res);
            if (ok == IntPtr.Zero) return false;
            int ht = res.ToInt32();
            // Skip window borders (10..17) and titlebar/sysmenu/min/max/close (2, 3, 8, 9, 20)
            return (ht >= 10 && ht <= 17) || ht == 2 || ht == 3 || ht == 8 || ht == 9 || ht == 20;
        }

        static ControlHitInfo ProbeOnce(System.Drawing.Point pt, IntPtr ownHwnd, double scale, CacheRequest cache)
        {
            var result = new ControlHitInfo();
            var npt = new Native.POINT { X = pt.X, Y = pt.Y };
            IntPtr hwnd = Native.WindowFromPoint(npt);
            if (hwnd == IntPtr.Zero || hwnd == ownHwnd) return result;

            IntPtr root = Native.GetAncestor(hwnd, Native.GA_ROOT);
            if (root == ownHwnd) return result;

            var sb = new StringBuilder(64);
            string cls = GetClassName(hwnd, sb, sb.Capacity) > 0 ? sb.ToString() : string.Empty;
            if (IsShellExcluded(hwnd, cls)) return result;
            if (root != IntPtr.Zero && root != hwnd) {
                var rsb = new StringBuilder(64);
                string rcls = GetClassName(root, rsb, rsb.Capacity) > 0 ? rsb.ToString() : string.Empty;
                if (rcls == "Shell_TrayWnd" || rcls == "Shell_SecondaryTrayWnd" ||
                    rcls == "Progman" || rcls == "WorkerW")
                    return result;
            }
            if (IsResizeOrCaption(hwnd, pt)) return result;

            uint cursorRole = CatCursor.CurrentRole();
            int uiaTypeId = 0;
            bool isReadOnly = false, hasWritableValue = false;
            Rectangle bounds = Rectangle.Empty;
            bool fromUia = false;

            try {
                using (cache.Activate()) {
                    AutomationElement el = AutomationElement.FromPoint(new System.Windows.Point(pt.X, pt.Y));
                    if (el != null) {
                        ControlType ct = el.Cached.ControlType;
                        int id = ct != null ? ct.Id : 0;
                        bool enabled = el.Cached.IsEnabled;
                        Rect r = el.Cached.BoundingRectangle;
                        ReadValueAccess(el, out isReadOnly, out hasWritableValue);

                        // Web/WPF buttons, links, tabs and inputs often wrap an inner Text (50020), Image (50006)
                        // or Custom (50026) leaf. Walk at most 2 ancestors to find an interactive container —
                        // NEVER promote a normal webpage paragraph/image up into the outer browser Document (50030)!
                        if (id == 50020 || id == 50006 || id == 50026) {
                            AutomationElement cur = el;
                            for (int hop = 0; hop < 2; hop++) {
                                AutomationElement parent = TreeWalker.ControlViewWalker.GetParent(cur, cache);
                                if (parent == null) break;
                                ControlType pct = parent.Cached.ControlType;
                                int pid = pct != null ? pct.Id : 0;
                                if (pid != 50030) {
                                    bool pRo, pWritable;
                                    ReadValueAccess(parent, out pRo, out pWritable);
                                    if (Classify(pid, null, 0, pRo, pWritable) != ControlKind.None) {
                                        id = pid;
                                        enabled = parent.Cached.IsEnabled;
                                        r = parent.Cached.BoundingRectangle;
                                        isReadOnly = pRo;
                                        hasWritableValue = pWritable;
                                        break;
                                    }
                                }
                                cur = parent;
                            }
                        }

                        if (enabled && !r.IsEmpty && !double.IsInfinity(r.Width) && !double.IsInfinity(r.Height) &&
                            r.Width > 4 && r.Height > 4) {
                            uiaTypeId = id;
                            bounds = new Rectangle(
                                (int)Math.Round(r.Left), (int)Math.Round(r.Top),
                                (int)Math.Round(r.Width), (int)Math.Round(r.Height));
                            fromUia = true;
                        }
                    }
                }
            } catch (ElementNotAvailableException) {
            } catch (InvalidOperationException) {
            } catch (COMException) {
            } catch (UnauthorizedAccessException) {
            }

            ControlKind kind = Classify(uiaTypeId, cls, cursorRole, isReadOnly, hasWritableValue);
            if (kind == ControlKind.None) return result;

            // If classified via Win32 class without UIA rect, read the Win32 child control rectangle.
            if (bounds.Width <= 0 && !fromUia &&
                (cls.Equals("Edit", StringComparison.OrdinalIgnoreCase) ||
                 cls.Equals("Button", StringComparison.OrdinalIgnoreCase) ||
                 cls.IndexOf("msctls_trackbar", StringComparison.OrdinalIgnoreCase) >= 0)) {
                Native.RECT wr;
                if (Native.GetWindowRect(hwnd, out wr) && wr.Right > wr.Left && wr.Bottom > wr.Top)
                    bounds = new Rectangle(wr.Left, wr.Top, wr.Right - wr.Left, wr.Bottom - wr.Top);
            }

            result.Kind = kind;
            result.Bounds = bounds;
            result.FromUia = fromUia;
            result.LargeArea = bounds.Width <= 0 || bounds.Width > 360 * scale || bounds.Height > 140 * scale;
            return result;
        }

        void WorkerLoop()
        {
            CacheRequest cache = null;
            try {
                cache = new CacheRequest();
                cache.TreeScope = TreeScope.Element;
                cache.AutomationElementMode = AutomationElementMode.Full;
                cache.Add(AutomationElement.ControlTypeProperty);
                cache.Add(AutomationElement.BoundingRectangleProperty);
                cache.Add(AutomationElement.IsEnabledProperty);
                cache.Add(ValuePattern.IsReadOnlyProperty);
            } catch {
                cache = null;
            }

            int lastProcessed = -1;
            while (!disposed) {
                wake.WaitOne(250);
                if (disposed) break;

                System.Drawing.Point pt;
                IntPtr ownHwnd;
                double scale;
                bool enabled;
                int ver;
                lock (gate) {
                    pt = reqPoint;
                    ownHwnd = reqOwnHwnd;
                    scale = reqScale;
                    enabled = reqEnabled;
                    ver = reqVersion;
                }
                if (!enabled || ver == lastProcessed) continue;
                lastProcessed = ver;

                ControlHitInfo hit = cache != null
                    ? ProbeOnce(pt, ownHwnd, scale, cache)
                    : FallbackProbe(pt, ownHwnd, scale);
                lock (gate) {
                    if (reqEnabled) latest = hit;
                }

                // Throttle cross-process UIA queries to ~10 Hz max so CPU stays negligible.
                if (!disposed) Thread.Sleep(95);
            }
        }

        static ControlHitInfo FallbackProbe(System.Drawing.Point pt, IntPtr ownHwnd, double scale)
        {
            var result = new ControlHitInfo();
            var npt = new Native.POINT { X = pt.X, Y = pt.Y };
            IntPtr hwnd = Native.WindowFromPoint(npt);
            if (hwnd == IntPtr.Zero || hwnd == ownHwnd) return result;
            var sb = new StringBuilder(64);
            string cls = GetClassName(hwnd, sb, sb.Capacity) > 0 ? sb.ToString() : string.Empty;
            if (IsShellExcluded(hwnd, cls) || IsResizeOrCaption(hwnd, pt)) return result;
            ControlKind kind = Classify(0, cls, CatCursor.CurrentRole());
            if (kind == ControlKind.None) return result;
            result.Kind = kind;
            result.LargeArea = true;
            return result;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try { wake.Set(); } catch { }
            try { worker.Join(250); } catch { }
            wake.Dispose();
        }
    }
}
