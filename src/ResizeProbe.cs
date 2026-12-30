// Cat cursor Lite - window-resize hot zone probe.
// Answers: "is this screen point on a resizable window's edge/corner?" (the 8 HT* resize zones).
// Primary: SendMessageTimeout(hwnd, WM_NCHITTEST) - authoritative, also respects scrollbars/caption
// buttons/custom frames. Fallback when that message cannot be delivered (elevated window / hung):
// geometric test against the visible frame bounds (WS_THICKFRAME only, never when maximized).
using System;
using System.Runtime.InteropServices;
using System.Text;

namespace CatCursorLite
{
    class ResizeHit
    {
        public IntPtr Hwnd;
        public int HT;          // WM_NCHITTEST code (10..17)
    }

    static class ResizeProbe
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetClassName(IntPtr hwnd, StringBuilder name, int count);

        internal static bool IsShellSurface(string name)
        {
            return name == "Progman" || name == "WorkerW" || name == "Shell_TrayWnd" ||
                   name == "Shell_SecondaryTrayWnd" || name == "SHELLDLL_DefView";
        }

        static IntPtr slowHwnd;
        static int slowUntilTick;

        // WM_NCHITTEST resize codes
        public const int HTLEFT = 10, HTRIGHT = 11, HTTOP = 12, HTTOPLEFT = 13,
                         HTTOPRIGHT = 14, HTBOTTOM = 15, HTBOTTOMLEFT = 16, HTBOTTOMRIGHT = 17;

        public static ResizeHit HitTest(int x, int y)
        {
            try
            {
                Native.POINT pt = new Native.POINT();
                pt.X = x; pt.Y = y;
                IntPtr hwnd = Native.WindowFromPoint(pt);
                if (hwnd == IntPtr.Zero) return null;
                IntPtr root = Native.GetAncestor(hwnd, Native.GA_ROOT);
                if (root == IntPtr.Zero) root = hwnd;
                // Desktop icons and taskbars never start a window resize.
                StringBuilder name = new StringBuilder(256);
                if (GetClassName(root, name, name.Capacity) == 0 || IsShellSurface(name.ToString())) return null;

                // 1) authoritative: ask the top-level window what this point means.
                //    Use a tight timeout and brief backoff per busy window so rapid
                //    top-edge clicks never stall the raw-input loop during modal sizing.
                int now = Environment.TickCount;
                if (root != slowHwnd || unchecked(now - slowUntilTick) >= 0)
                {
                    IntPtr lParam = (IntPtr)(((y & 0xFFFF) << 16) | (x & 0xFFFF));
                    IntPtr res = IntPtr.Zero;
                    IntPtr ok = Native.SendMessageTimeout(root, Native.WM_NCHITTEST, IntPtr.Zero, lParam,
                        Native.SMTO_ABORTIFHUNG | Native.SMTO_BLOCK, 12, out res);
                    if (ok != IntPtr.Zero)
                    {
                        int ht = (int)(res.ToInt64() & 0xFFFF);
                        if (ht >= HTLEFT && ht <= HTBOTTOMRIGHT)
                        {
                            ResizeHit h = new ResizeHit();
                            h.Hwnd = root; h.HT = ht;
                            return h;
                        }
                        return null;   // HTCLIENT / HTCAPTION / HTSCROLL / HTCLOSE ...: definitely not a resize border
                    }
                    slowHwnd = root;
                    slowUntilTick = unchecked(now + 500);
                }

                // 2) fallback: message blocked or timed out -> geometric edge test
                return GeometricHit(root, x, y);
            }
            catch { return null; }
        }

        static ResizeHit GeometricHit(IntPtr root, int x, int y)
        {
            if (!Native.IsWindow(root) || !Native.IsWindowVisible(root) || Native.IsIconic(root)) return null;
            int style = Native.GetWindowLong(root, Native.GWL_STYLE);
            if ((style & Native.WS_THICKFRAME) == 0 || (style & Native.WS_MAXIMIZE) != 0) return null;

            Native.RECT r;
            int hr = Native.DwmGetWindowAttribute(root, 9 /* DWMWA_EXTENDED_FRAME_BOUNDS */, out r, Marshal.SizeOf(typeof(Native.RECT)));
            if (hr != 0)
            {
                if (!Native.GetWindowRect(root, out r)) return null;
            }

            int dpi = (int)Native.GetDpiForWindow(root);
            if (dpi <= 0) dpi = 96;
            int tol = Math.Max(6, (int)Math.Round(8.0 * dpi / 96.0));   // 可见边框内/外 ~8px（按 DPI 缩放）

            if (x < r.Left - tol || x > r.Right + tol || y < r.Top - tol || y > r.Bottom + tol) return null;
            bool left = x >= r.Left - tol && x <= r.Left + tol;
            bool right = x >= r.Right - tol && x <= r.Right + tol;
            bool top = y >= r.Top - tol && y <= r.Top + tol;
            bool bottom = y >= r.Bottom - tol && y <= r.Bottom + tol;

            int ht = 0;
            if (top && left) ht = HTTOPLEFT;
            else if (top && right) ht = HTTOPRIGHT;
            else if (bottom && left) ht = HTBOTTOMLEFT;
            else if (bottom && right) ht = HTBOTTOMRIGHT;
            else if (left) ht = HTLEFT;
            else if (right) ht = HTRIGHT;
            else if (top) ht = HTTOP;
            else if (bottom) ht = HTBOTTOM;
            if (ht == 0) return null;

            ResizeHit h = new ResizeHit();
            h.Hwnd = root; h.HT = ht;
            return h;
        }
    }
}
