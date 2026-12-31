using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace CatCursorLite
{
    enum PerchAnchorKind
    {
        WindowTop = 0,
        TaskbarTop = 1,
        EdgePeek = 2
    }

    struct WindowEdgeInfo
    {
        public bool Valid;
        public IntPtr Hwnd;
        public Rectangle Rect;
        public PerchAnchorKind AnchorKind;
        public int EdgeSide;       // For EdgePeek: -1 = left monitor edge, +1 = right monitor edge
        public bool FullscreenApp; // True when foreground app covers the entire monitor (video/PPT/game)
    }

    // Lightweight, read-only Win32 foreground window & taskbar/fullscreen companion probe.
    // - Uses DwmGetWindowAttribute(DWMWA_EXTENDED_FRAME_BOUNDS) to strip invisible Win10/11 shadows.
    // - Supports 60 Hz locked tracking on the perched window, cross-window neighbor detection,
    //   WM_NCHITTEST(HTCAPTION) detection for smooth title-bar drag riding, maximized taskbar/edge-peek
    //   fallbacks, and borderless/exclusive fullscreen quiet-mode detection.
    static class WindowPerchProbe
    {
        [StructLayout(LayoutKind.Sequential)]
        struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        struct POINT { public int X, Y; }

        const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
        const uint WS_CHILD = 0x40000000, WS_CAPTION = 0x00C00000, WS_THICKFRAME = 0x00040000, WS_MAXIMIZE = 0x01000000;
        const uint WS_EX_TOOLWINDOW = 0x00000080, WS_EX_NOACTIVATE = 0x08000000;
        const uint GA_ROOT = 2;
        const uint WM_NCHITTEST = 0x0084;
        const uint SMTO_BLOCK = 0x0001, SMTO_ABORTIFHUNG = 0x0002;
        const int HTCAPTION = 2;

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll", CharSet = CharSet.Auto)] static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int max);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")] static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int idx);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT pt);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hWnd, uint flags);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hWnd, int attr, out RECT rect, int size);

        internal static bool IsExcludedClass(string cls)
        {
            if (string.IsNullOrEmpty(cls)) return true;
            return cls == "Progman" || cls == "WorkerW" || cls == "SHELLDLL_DefView" ||
                cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd" ||
                cls == "NotifyIconOverflowWindow" || cls == "TopLevelWindowForOverflowXamlIsland" ||
                cls == "Windows.UI.Core.CoreWindow" || cls == "TaskListThumbnailWnd" ||
                cls == "DV2ControlHost" || cls == "MultitaskingViewFrame" ||
                cls == "XamlExplorerHostIslandWindow" || cls == "tooltips_class32" ||
                cls == "#32768" || cls == "ForegroundStaging";
        }

        // Pure geometry & style eligibility check for floating WindowTop perching (unit-testable offline).
        internal static bool IsEligibleWindow(string cls, uint style, uint exStyle, bool iconic, bool zoomed,
            Rectangle rect, Rectangle monitorArea, double scale)
        {
            if (iconic || zoomed || IsExcludedClass(cls)) return false;
            if ((style & WS_CHILD) != 0) return false;
            if ((exStyle & (WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE)) != 0) return false;
            double s = Math.Max(.5, scale);
            if (rect.Width < 220 * s || rect.Height < 140 * s) return false;
            // Require sufficient vertical headroom above the window's top edge so head/ears never clip.
            if (rect.Top < monitorArea.Top + 96 * s || rect.Top > monitorArea.Bottom - 70 * s) return false;
            int visLeft = Math.Max(rect.Left, monitorArea.Left);
            int visRight = Math.Min(rect.Right, monitorArea.Right);
            if (visRight - visLeft < 140 * s) return false;
            return true;
        }

        // Pure detector for exclusive or borderless fullscreen video / presentation / game windows.
        // Decorated or maximized browser/app windows (e.g. Chrome on auto-hide taskbar) are NOT fullscreen!
        internal static bool IsFullscreenWindow(string cls, uint style, uint exStyle, bool iconic,
            Rectangle rect, Rectangle monitorBounds)
        {
            if (iconic || IsExcludedClass(cls)) return false;
            if ((style & WS_CHILD) != 0) return false;
            if ((exStyle & (WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE)) != 0) return false;
            if ((style & WS_MAXIMIZE) != 0 && (style & (WS_CAPTION | WS_THICKFRAME)) != 0) return false;
            if ((style & (WS_CAPTION | WS_THICKFRAME)) == (WS_CAPTION | WS_THICKFRAME)) return false;
            return rect.Left <= monitorBounds.Left + 2 && rect.Top <= monitorBounds.Top + 2 &&
                   rect.Right >= monitorBounds.Right - 2 && rect.Bottom >= monitorBounds.Bottom - 2;
        }

        // Pure fallback builder when the active window is maximized or pinned near the top of the screen:
        // picks EdgePeek when cursor rests near the left/right monitor border (or taskbar is hidden),
        // otherwise perches cozily on top of the bottom taskbar edge.
        internal static WindowEdgeInfo BuildMaximizedFallback(IntPtr hwnd, Rectangle monitorBounds,
            Rectangle workArea, Point cursor, double scale, bool preferEdgePeek)
        {
            double s = Math.Max(.5, scale);
            int taskbarH = monitorBounds.Bottom - workArea.Bottom;
            bool hasBottomTaskbar = taskbarH >= (int)Math.Round(22 * s) && workArea.Width >= (int)Math.Round(360 * s);
            bool nearLeft = cursor.X <= monitorBounds.Left + 115 * s;
            bool nearRight = cursor.X >= monitorBounds.Right - 115 * s;
            bool midY = cursor.Y >= workArea.Top + 110 * s && cursor.Y <= workArea.Bottom - 110 * s;

            if (!hasBottomTaskbar || preferEdgePeek || ((nearLeft || nearRight) && midY)) {
                int side = nearLeft ? -1 : (nearRight ? 1 : (cursor.X < (monitorBounds.Left + monitorBounds.Right) / 2 ? -1 : 1));
                return new WindowEdgeInfo {
                    Valid = true,
                    Hwnd = hwnd,
                    Rect = workArea,
                    AnchorKind = PerchAnchorKind.EdgePeek,
                    EdgeSide = side
                };
            }

            return new WindowEdgeInfo {
                Valid = true,
                Hwnd = hwnd,
                Rect = new Rectangle(workArea.Left, workArea.Bottom, workArea.Width, taskbarH),
                AnchorKind = PerchAnchorKind.TaskbarTop
            };
        }

        static bool BelongsToMonitor(Rectangle rect, Rectangle monitorBounds)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return false;
            int cx = rect.Left + rect.Width / 2, cy = rect.Top + rect.Height / 2;
            if (monitorBounds.Contains(cx, cy)) return true;
            Rectangle inter = Rectangle.Intersect(rect, monitorBounds);
            if (inter.Width <= 0 || inter.Height <= 0) return false;
            double rectArea = (double)rect.Width * rect.Height;
            double interArea = (double)inter.Width * inter.Height;
            return interArea >= rectArea * .40;
        }

        static bool TryVisibleBounds(IntPtr hwnd, out Rectangle rect)
        {
            RECT r;
            try {
                if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out r, Marshal.SizeOf(typeof(RECT))) == 0 &&
                    r.Right > r.Left && r.Bottom > r.Top) {
                    rect = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
                    return true;
                }
            } catch { }
            if (GetWindowRect(hwnd, out r) && r.Right > r.Left && r.Bottom > r.Top) {
                rect = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
                return true;
            }
            rect = Rectangle.Empty;
            return false;
        }

        // Read-only Win32 check: returns true when a left-button press lands on the draggable caption
        // (HTCAPTION) of the currently perched window, with a safe-center band fallback for custom-chrome
        // apps (VS Code / Electron / WeChat / UWP) and UIPI-protected elevated windows.
        public static bool IsOnWindowCaption(IntPtr perchedHwnd, Point pt, Rectangle perchedRect, double scale)
        {
            try {
                if (perchedHwnd == IntPtr.Zero) return false;
                double s = Math.Max(.5, scale);
                if (pt.X < perchedRect.Left - 4 || pt.X > perchedRect.Right + 4 ||
                    pt.Y < perchedRect.Top - 4 || pt.Y > perchedRect.Top + 68 * s)
                    return false;
                IntPtr hit = WindowFromPoint(new POINT { X = pt.X, Y = pt.Y });
                if (hit == IntPtr.Zero) return false;
                IntPtr root = GetAncestor(hit, GA_ROOT);
                if (root != perchedHwnd) return false;
                bool inSafeCaptionBand = pt.Y >= perchedRect.Top && pt.Y <= perchedRect.Top + 34 * s &&
                    pt.X >= perchedRect.Left + 44 * s && pt.X <= perchedRect.Right - 140 * s;
                IntPtr lParam = new IntPtr(((pt.Y & 0xFFFF) << 16) | (pt.X & 0xFFFF));
                IntPtr res;
                IntPtr ok = SendMessageTimeout(perchedHwnd, WM_NCHITTEST, IntPtr.Zero, lParam,
                    SMTO_BLOCK | SMTO_ABORTIFHUNG, 20, out res);
                if (ok == IntPtr.Zero) return inSafeCaptionBand;
                int ht = res.ToInt32();
                return ht == HTCAPTION || (ht == 1 && inSafeCaptionBand);
            } catch {
                return false;
            }
        }

        // Read-only Win32 hit test: when clicking outside the currently perched window A, check
        // whether the click landed on ANOTHER eligible floating window B so Motion can immediately
        // launch a direct CrossHop from Window A onto Window B on the click itself!
        public static WindowEdgeInfo QueryNeighborAtPoint(Point pt, IntPtr ownHwnd, IntPtr excludeHwnd,
            Rectangle monitorArea, double scale)
        {
            var none = new WindowEdgeInfo();
            try {
                IntPtr hit = WindowFromPoint(new POINT { X = pt.X, Y = pt.Y });
                if (hit == IntPtr.Zero) return none;
                IntPtr root = GetAncestor(hit, GA_ROOT);
                if (root == IntPtr.Zero || root == ownHwnd || root == excludeHwnd || !IsWindowVisible(root))
                    return none;
                bool iconic = IsIconic(root);
                bool zoomed = IsZoomed(root);
                var sb = new StringBuilder(96);
                if (GetClassName(root, sb, sb.Capacity) <= 0) return none;
                uint style = unchecked((uint)GetWindowLongPtr64(root, GWL_STYLE).ToInt64());
                uint exStyle = unchecked((uint)GetWindowLongPtr64(root, GWL_EXSTYLE).ToInt64());
                Rectangle rect;
                if (!TryVisibleBounds(root, out rect)) return none;
                if (!IsEligibleWindow(sb.ToString(), style, exStyle, iconic, zoomed, rect, monitorArea, scale))
                    return none;
                return new WindowEdgeInfo {
                    Valid = true,
                    Hwnd = root,
                    Rect = rect,
                    AnchorKind = PerchAnchorKind.WindowTop
                };
            } catch {
                return none;
            }
        }

        // Ultra-fast per-frame (60 Hz) bounds tracker for an already-perched companion session.
        // If focus switches to another eligible window, returns that window's WindowEdgeInfo so
        // Motion can perform a direct parabolic CrossHop from Window A to Window B.
        public static WindowEdgeInfo Track(IntPtr hwnd, PerchAnchorKind anchorKind, int edgeSide,
            IntPtr ownHwnd, Rectangle monitorBounds, Rectangle workArea, Point cursor, double scale)
        {
            var none = new WindowEdgeInfo();
            try {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero) return none;

                if (anchorKind == PerchAnchorKind.TaskbarTop || anchorKind == PerchAnchorKind.EdgePeek) {
                    if (fg != ownHwnd && IsWindowVisible(fg)) {
                        var sb = new StringBuilder(96);
                        string cls = GetClassName(fg, sb, sb.Capacity) > 0 ? sb.ToString() : string.Empty;
                        // Exit TaskbarTop/EdgePeek cleanly after Win+D or minimizing the backing window.
                        if (IsExcludedClass(cls) && (hwnd == IntPtr.Zero || !IsWindowVisible(hwnd) || IsIconic(hwnd)))
                            return none;
                        uint style = unchecked((uint)GetWindowLongPtr64(fg, GWL_STYLE).ToInt64());
                        uint exStyle = unchecked((uint)GetWindowLongPtr64(fg, GWL_EXSTYLE).ToInt64());
                        bool iconic = IsIconic(fg);
                        bool zoomed = IsZoomed(fg);
                        Rectangle fgRect;
                        if (TryVisibleBounds(fg, out fgRect)) {
                            if (BelongsToMonitor(fgRect, monitorBounds) &&
                                IsFullscreenWindow(cls, style, exStyle, iconic, fgRect, monitorBounds))
                                return new WindowEdgeInfo { FullscreenApp = true };
                            if (IsEligibleWindow(cls, style, exStyle, iconic, zoomed, fgRect, monitorBounds, scale))
                                return new WindowEdgeInfo { Valid = true, Hwnd = fg, Rect = fgRect, AnchorKind = PerchAnchorKind.WindowTop };
                        }
                    }
                    // Keep existing taskbar/edge-peek anchor locked smoothly until fullscreen or floating window appears.
                    if (anchorKind == PerchAnchorKind.TaskbarTop) {
                        int tbH = monitorBounds.Bottom - workArea.Bottom;
                        if (tbH >= (int)Math.Round(22 * Math.Max(.5, scale))) {
                            return new WindowEdgeInfo {
                                Valid = true,
                                Hwnd = hwnd,
                                Rect = new Rectangle(workArea.Left, workArea.Bottom, workArea.Width, tbH),
                                AnchorKind = PerchAnchorKind.TaskbarTop
                            };
                        }
                        return none;
                    }
                    return new WindowEdgeInfo {
                        Valid = true,
                        Hwnd = hwnd,
                        Rect = workArea,
                        AnchorKind = PerchAnchorKind.EdgePeek,
                        EdgeSide = edgeSide == 0 ? 1 : edgeSide
                    };
                }

                // Floating WindowTop 60 Hz tracking
                if (hwnd == IntPtr.Zero || hwnd == ownHwnd || !IsWindowVisible(hwnd))
                    return Query(ownHwnd, monitorBounds, workArea, cursor, scale);
                if (fg != hwnd && fg != ownHwnd)
                    return Query(ownHwnd, monitorBounds, workArea, cursor, scale);
                if (IsIconic(hwnd) || IsZoomed(hwnd))
                    return Query(ownHwnd, monitorBounds, workArea, cursor, scale);

                Rectangle rect;
                if (!TryVisibleBounds(hwnd, out rect)) return none;
                double s = Math.Max(.5, scale);
                if (rect.Width < 220 * s || rect.Height < 140 * s) return none;
                if (rect.Top < monitorBounds.Top + 96 * s || rect.Top > monitorBounds.Bottom - 70 * s) return none;
                int visLeft = Math.Max(rect.Left, monitorBounds.Left);
                int visRight = Math.Min(rect.Right, monitorBounds.Right);
                if (visRight - visLeft < 140 * s) return none;
                return new WindowEdgeInfo { Valid = true, Hwnd = hwnd, Rect = rect, AnchorKind = PerchAnchorKind.WindowTop };
            } catch {
                return none;
            }
        }

        public static WindowEdgeInfo Query(IntPtr ownHwnd, Rectangle monitorBounds, Rectangle workArea, Point cursor, double scale)
        {
            var none = new WindowEdgeInfo();
            try {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero || fg == ownHwnd || !IsWindowVisible(fg)) return none;
                bool iconic = IsIconic(fg);
                bool zoomed = IsZoomed(fg);
                var sb = new StringBuilder(96);
                if (GetClassName(fg, sb, sb.Capacity) <= 0) return none;
                string cls = sb.ToString();
                uint style = unchecked((uint)GetWindowLongPtr64(fg, GWL_STYLE).ToInt64());
                uint exStyle = unchecked((uint)GetWindowLongPtr64(fg, GWL_EXSTYLE).ToInt64());
                Rectangle rect;
                if (!TryVisibleBounds(fg, out rect)) return none;

                // 1. Detect exclusive or borderless fullscreen video/game/presentation -> enter quiet mode.
                if (BelongsToMonitor(rect, monitorBounds) &&
                    IsFullscreenWindow(cls, style, exStyle, iconic, rect, monitorBounds))
                    return new WindowEdgeInfo { FullscreenApp = true };

                // 2. Classic floating window top-border perching.
                if (IsEligibleWindow(cls, style, exStyle, iconic, zoomed, rect, monitorBounds, scale)) {
                    int probeX = Math.Max(rect.Left + 48, Math.Min(rect.Right - 120, (rect.Left + rect.Right) / 2));
                    int probeY = rect.Top + 6;
                    IntPtr hit = WindowFromPoint(new POINT { X = probeX, Y = probeY });
                    if (hit != IntPtr.Zero) {
                        IntPtr root = GetAncestor(hit, GA_ROOT);
                        if (root != IntPtr.Zero && root != fg && root != ownHwnd) return none;
                    }
                    return new WindowEdgeInfo { Valid = true, Hwnd = fg, Rect = rect, AnchorKind = PerchAnchorKind.WindowTop };
                }

                // 3. Maximized or top-pinned normal window fallback -> taskbar perch or screen edge peek!
                bool normalApp = !iconic && !IsExcludedClass(cls) &&
                    (style & WS_CHILD) == 0 && (exStyle & (WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE)) == 0 &&
                    rect.Width >= 220 * Math.Max(.5, scale) && rect.Height >= 140 * Math.Max(.5, scale) &&
                    BelongsToMonitor(rect, monitorBounds);
                if (normalApp && (zoomed || rect.Top < monitorBounds.Top + 96 * Math.Max(.5, scale))) {
                    return BuildMaximizedFallback(fg, monitorBounds, workArea, cursor, scale, false);
                }

                return none;
            } catch {
                return none;
            }
        }
    }
}
