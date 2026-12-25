// Cat cursor Lite - Win32 interop: cursor hiding, global mouse hook, window helpers.
using System;
using System.Runtime.InteropServices;

namespace CatCursorLite
{
    static class Native
    {
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_LAYERED = 0x00080000;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        public const int WS_EX_NOREDIRECTIONBITMAP = 0x00200000;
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

        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        public delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool GetCursorPos(out POINT lpPoint);
        [DllImport("user32.dll")]
        public static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")]
        public static extern int GetWindowLong(IntPtr hwnd, int nIndex);
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")]
        public static extern IntPtr WindowFromPoint(POINT pt);

        // ---- global low level mouse hook ----
        const int WH_MOUSE_LL = 14;
        const int WM_LBUTTONDOWN = 0x0201, WM_RBUTTONDOWN = 0x0204, WM_MBUTTONDOWN = 0x0207;
        const int WM_LBUTTONUP = 0x0202, WM_RBUTTONUP = 0x0205, WM_MBUTTONUP = 0x0208;
        const int WM_XBUTTONDOWN = 0x020B, WM_MOUSEWHEEL = 0x020A, WM_MOUSEHWHEEL = 0x020E;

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

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")]
        public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll")]
        public static extern IntPtr GetModuleHandle(string lpModuleName);

        // ---- system cursor hiding (same technique as the Electron helper) ----
        const uint SPI_SETCURSORS = 0x0057;
        const uint SPIF_SENDCHANGE = 0x02;

        public static readonly uint[] CursorIds = new uint[] {
            32512, // OCR_NORMAL
            32513, // OCR_IBEAM
            32514, // OCR_WAIT
            32515, // OCR_CROSS
            32516, // OCR_UP
            32642, // OCR_SIZENWSE
            32643, // OCR_SIZENESW
            32644, // OCR_SIZEWE
            32645, // OCR_SIZENS
            32646, // OCR_SIZEALL
            32648, // OCR_NO
            32649, // OCR_HAND
            32650, // OCR_APPSTARTING
            32651  // OCR_HELP
        };

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetSystemCursor(IntPtr hcur, uint id);
        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr CreateIcon(IntPtr hInstance, int nWidth, int nHeight, byte cPlanes, byte cBitsPixel, byte[] lpbANDbits, byte[] lpbXORbits);
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SystemParametersInfo(uint uiAction, uint uiParam, IntPtr pvParam, uint fWinIni);
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool DestroyCursor(IntPtr hCursor);
    }

    /// <summary>Replaces the 14 system cursors with a fully transparent cursor (and restores them).</summary>
    static class CursorHider
    {
        static bool hidden;
        static readonly object gate = new object();

        public static bool IsHidden { get { return hidden; } }

        static IntPtr MakeBlankCursor()
        {
            // 32x32 monochrome cursor; AND-mask all 1 (screen stays), XOR-mask all 0 -> invisible.
            byte[] andMask = new byte[32 * 32 / 8];
            byte[] xorMask = new byte[32 * 32 / 8];
            for (int i = 0; i < andMask.Length; i++) andMask[i] = 0xFF;
            return Native.CreateIcon(IntPtr.Zero, 32, 32, 1, 1, andMask, xorMask);
        }

        /// <summary>Returns number of cursors replaced, or -1 if already hidden.</summary>
        public static int Hide()
        {
            lock (gate)
            {
                if (hidden) return -1;
                int ok = 0;
                for (int i = 0; i < 14; i++)
                {
                    IntPtr h = MakeBlankCursor();
                    if (h == IntPtr.Zero) continue;
                    if (Native.SetSystemCursor(h, Native.CursorIds[i])) ok++;
                    else Native.DestroyCursor(h);
                }
                hidden = ok > 0;
                return ok;
            }
        }

        public static bool Show()
        {
            lock (gate)
            {
                if (!hidden) return false;
                bool ok = Native.SystemParametersInfo(0x0057, 0, IntPtr.Zero, 0x02);
                hidden = false;
                return ok;
            }
        }
    }

    /// <summary>WH_MOUSE_LL global mouse hook (buttons + wheel). Must be installed on a thread that pumps messages.</summary>
    class MouseHook : IDisposable
    {
        Native.HookProc proc; // keep delegate alive
        IntPtr handle;
        public bool Installed { get { return handle != IntPtr.Zero; } }

        /// <summary>Raw button code: "L", "R", "M", "X1", "X2".</summary>
        public event Action<string> ButtonDown;
        /// <summary>Raw button code: "L", "R", "M".</summary>
        public event Action<string> ButtonUp;
        /// <summary>Wheel delta (multiples of 120 per notch).</summary>
        public event Action<int> Wheel;
        public event Action<int> HWheel;
        public event Action<string> Error;

        public void Install()
        {
            if (handle != IntPtr.Zero) return;
            proc = new Native.HookProc(Callback);
            handle = Native.SetWindowsHookEx(14, proc, Native.GetModuleHandle(null), 0);
            if (handle == IntPtr.Zero)
            {
                if (Error != null) Error("SetWindowsHookEx failed " + Marshal.GetLastWin32Error());
            }
        }

        IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                try
                {
                    int msg = wParam.ToInt32();
                    if (msg == 0x0201) { if (ButtonDown != null) ButtonDown("L"); }
                    else if (msg == 0x0204) { if (ButtonDown != null) ButtonDown("R"); }
                    else if (msg == 0x0207) { if (ButtonDown != null) ButtonDown("M"); }
                    else if (msg == 0x020B)
                    {
                        Native.MSLLHOOKSTRUCT x = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                        string btn = ((x.mouseData >> 16) & 0xFFFF) == 1 ? "X1" : "X2";
                        if (ButtonDown != null) ButtonDown(btn);
                    }
                    else if (msg == 0x0202) { if (ButtonUp != null) ButtonUp("L"); }
                    else if (msg == 0x0205) { if (ButtonUp != null) ButtonUp("R"); }
                    else if (msg == 0x0208) { if (ButtonUp != null) ButtonUp("M"); }
                    else if (msg == 0x020A)
                    {
                        Native.MSLLHOOKSTRUCT w = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                        int delta = (short)((w.mouseData >> 16) & 0xFFFF);
                        if (Wheel != null) Wheel(delta);
                    }
                    else if (msg == 0x020E)
                    {
                        Native.MSLLHOOKSTRUCT w = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                        int delta = (short)((w.mouseData >> 16) & 0xFFFF);
                        if (HWheel != null) HWheel(delta);
                    }
                }
                catch { }
            }
            return Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
        }

        public void Dispose()
        {
            if (handle != IntPtr.Zero)
            {
                Native.UnhookWindowsHookEx(handle);
                handle = IntPtr.Zero;
            }
        }
    }
}