using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace CatCursorLite
{
    struct WindowEdgeInfo
    {
        public bool Valid;
        public IntPtr Hwnd;
        public Rectangle Rect;
    }

    // Lightweight, read-only Win32 foreground window top-border probe.
    // Uses DwmGetWindowAttribute(DWMWA_EXTENDED_FRAME_BOUNDS) to strip invisible Win10/11
    // shadow margins so the cat's paws land pixel-accurately on the visible title-bar edge.
    static class WindowPerchProbe
    {
        [StructLayout(LayoutKind.Sequential)]
        struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        struct POINT { public int X, Y; }

        const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
        const uint WS_CHILD = 0x40000000;
        const uint WS_EX_TOOLWINDOW = 0x00000080, WS_EX_NOACTIVATE = 0x08000000;
        const uint GA_ROOT = 2;

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll", CharSet = CharSet.Auto)] static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int max);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")] static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int idx);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT pt);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hWnd, uint flags);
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

        // Pure geometry & style eligibility check (unit-testable offline without live Win32 windows).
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

        // Ultra-fast per-frame (60 Hz) bounds tracker for an already-perched window handle.
        // Avoids fragile single-pixel WindowFromPoint occlusion glitches on Electron/Chrome borders
        // and keeps the perched cat locked smoothly at 60 FPS when dragging the window.
        public static WindowEdgeInfo Track(IntPtr hwnd, IntPtr ownHwnd, Rectangle monitorArea, double scale)
        {
            var none = new WindowEdgeInfo();
            try {
                if (hwnd == IntPtr.Zero || hwnd == ownHwnd || !IsWindowVisible(hwnd)) return none;
                if (IsIconic(hwnd) || IsZoomed(hwnd)) return none;
                IntPtr fg = GetForegroundWindow();
                if (fg != hwnd && fg != ownHwnd) return none;
                Rectangle rect;
                if (!TryVisibleBounds(hwnd, out rect)) return none;
                double s = Math.Max(.5, scale);
                if (rect.Width < 220 * s || rect.Height < 140 * s) return none;
                if (rect.Top < monitorArea.Top + 96 * s || rect.Top > monitorArea.Bottom - 70 * s) return none;
                int visLeft = Math.Max(rect.Left, monitorArea.Left);
                int visRight = Math.Min(rect.Right, monitorArea.Right);
                if (visRight - visLeft < 140 * s) return none;
                return new WindowEdgeInfo { Valid = true, Hwnd = hwnd, Rect = rect };
            } catch {
                return none;
            }
        }

        public static WindowEdgeInfo Query(IntPtr ownHwnd, Rectangle monitorArea, double scale)
        {
            var none = new WindowEdgeInfo();
            try {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero || fg == ownHwnd || !IsWindowVisible(fg)) return none;
                bool iconic = IsIconic(fg);
                bool zoomed = IsZoomed(fg);
                var sb = new StringBuilder(96);
                if (GetClassName(fg, sb, sb.Capacity) <= 0) return none;
                uint style = unchecked((uint)GetWindowLongPtr64(fg, GWL_STYLE).ToInt64());
                uint exStyle = unchecked((uint)GetWindowLongPtr64(fg, GWL_EXSTYLE).ToInt64());
                Rectangle rect;
                if (!TryVisibleBounds(fg, out rect)) return none;
                if (!IsEligibleWindow(sb.ToString(), style, exStyle, iconic, zoomed, rect, monitorArea, scale))
                    return none;

                // Confirm the top edge isn't obscured by another topmost/overlapping window.
                int probeX = Math.Max(rect.Left + 48, Math.Min(rect.Right - 120, (rect.Left + rect.Right) / 2));
                int probeY = rect.Top + 6;
                IntPtr hit = WindowFromPoint(new POINT { X = probeX, Y = probeY });
                if (hit != IntPtr.Zero) {
                    IntPtr root = GetAncestor(hit, GA_ROOT);
                    if (root != IntPtr.Zero && root != fg && root != ownHwnd) return none;
                }

                return new WindowEdgeInfo { Valid = true, Hwnd = fg, Rect = rect };
            } catch {
                return none;
            }
        }
    }
}
