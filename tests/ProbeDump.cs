// Diagnostic for the window-resize hot zone probe: for each "x,y" argument prints
// WindowFromPoint -> root ancestor -> WM_NCHITTEST result + style / frame bounds.
// Must run Per-Monitor-V2 aware (it sets the context itself).
using System;
using System.Runtime.InteropServices;
using System.Text;

class ProbeDump
{
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr res);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int idx);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr v);

    static string Desc(IntPtr h)
    {
        if (h == IntPtr.Zero) return "(null)";
        StringBuilder sb = new StringBuilder(128); GetClassName(h, sb, 128);
        uint pid; GetWindowThreadProcessId(h, out pid);
        return string.Format("0x{0:X} pid={1} class={2}", h.ToInt64(), pid, sb);
    }

    static void Main(string[] args)
    {
        try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }
        foreach (string a in args)
        {
            string[] p = a.Split(',');
            int x = int.Parse(p[0]), y = int.Parse(p[1]);
            POINT pt; pt.X = x; pt.Y = y;
            IntPtr h = WindowFromPoint(pt);
            IntPtr root = h == IntPtr.Zero ? IntPtr.Zero : GetAncestor(h, 2);
            Console.WriteLine("point {0},{1}: wfp={2}  root={3}", x, y, Desc(h), Desc(root));
            if (root == IntPtr.Zero) continue;
            int style = GetWindowLong(root, -16);
            RECT wr, fr; GetWindowRect(root, out wr);
            int hr = DwmGetWindowAttribute(root, 9, out fr, Marshal.SizeOf(typeof(RECT)));
            IntPtr lParam = (IntPtr)(((y & 0xFFFF) << 16) | (x & 0xFFFF));
            IntPtr res;
            IntPtr ok = SendMessageTimeout(root, 0x0084, IntPtr.Zero, lParam, 0x0002 | 0x0001, 30, out res);
            Console.WriteLine("   style=0x{0:X8} thick={1} max={2} rect=({3},{4})-({5},{6}) dwmExt(hr={7})=({8},{9})-({10},{11})  NCHITTEST ok={12} res={13}",
                style, (style & 0x40000) != 0, (style & 0x01000000) != 0, wr.Left, wr.Top, wr.Right, wr.Bottom,
                hr, fr.Left, fr.Top, fr.Right, fr.Bottom,
                ok != IntPtr.Zero, ok != IntPtr.Zero ? res.ToInt64().ToString() : "err" + Marshal.GetLastWin32Error());
        }
    }
}