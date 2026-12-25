// Test-only resizable target window for the window-resize ("tug") e2e test:
// ResizeTarget.exe x y w h ms [label]
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

class ResizeTarget : Form
{
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")]
    static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();

    string label;
    Timer timer;

    public ResizeTarget(int x, int y, int w, int h, int ms, string label)
    {
        this.label = label;
        FormBorderStyle = FormBorderStyle.Sizable;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        Bounds = new Rectangle(x, y, w, h);
        Text = label;
        BackColor = Color.FromArgb(242, 244, 248);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        timer = new Timer();
        timer.Interval = ms;
        timer.Tick += delegate { timer.Stop(); Close(); };
        timer.Start();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0003); // HWND_TOPMOST | NOSIZE | NOMOVE
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        using (Font f = new Font("Microsoft YaHei UI", 16f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Color.FromArgb(60, 80, 105)))
        {
            g.DrawString(label ?? "resize target (test window)", f, b, 26, 22);
        }
        using (Font f2 = new Font("Microsoft YaHei UI", 11f))
        using (SolidBrush b2 = new SolidBrush(Color.FromArgb(120, 135, 155)))
        {
            g.DrawString("测试窗口：按住右边框拖动，「拔河猫」应咬住边框使劲", f2, b2, 28, 68);
        }
    }

    [STAThread]
    static void Main(string[] args)
    {
        try { if (!SetProcessDpiAwarenessContext(new IntPtr(-4))) SetProcessDPIAware(); } catch { try { SetProcessDPIAware(); } catch { } }
        int x = 2900, y = 500, w = 760, h = 520, ms = 12000;
        string label = "拖拽测试窗口";
        if (args.Length >= 5)
        {
            int.TryParse(args[0], out x); int.TryParse(args[1], out y);
            int.TryParse(args[2], out w); int.TryParse(args[3], out h);
            int.TryParse(args[4], out ms);
        }
        if (args.Length >= 6) label = args[5];
        Application.Run(new ResizeTarget(x, y, w, h, ms, label));
    }
}