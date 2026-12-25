// Test-only backdrop window for clean screenshots: Backdrop.exe x y w h ms [label]
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

class Backdrop : Form
{
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")]
    static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();

    string label;
    Timer timer;

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        // Force the window to the top of the topmost band (beats fullscreen browser video etc.).
        SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0003); // HWND_TOPMOST | NOSIZE | NOMOVE
    }

    public Backdrop(int x, int y, int w, int h, int ms, string label)
    {
        this.label = label;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        Bounds = new Rectangle(x, y, w, h);
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        timer = new Timer();
        timer.Interval = ms;
        timer.Tick += delegate { timer.Stop(); Close(); };
        timer.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Rectangle r = ClientRectangle;
        using (LinearGradientBrush b = new LinearGradientBrush(r, Color.FromArgb(22, 44, 66), Color.FromArgb(120, 158, 178), 35f))
        {
            g.FillRectangle(b, r);
        }
        using (SolidBrush soft = new SolidBrush(Color.FromArgb(26, 255, 255, 255)))
        {
            for (int i = 0; i < 10; i++)
            {
                g.FillEllipse(soft, 60 + i * 90, 70 + (i % 3) * 140, 120, 120);
            }
        }
        using (Font f = new Font("Segoe UI", 20f, FontStyle.Bold))
        using (SolidBrush tb = new SolidBrush(Color.FromArgb(215, 255, 255, 255)))
        {
            g.DrawString(label ?? "Cat cursor Lite", f, tb, 30, r.Height - 70);
        }
        using (Font f2 = new Font("Segoe UI", 11f))
        using (SolidBrush tb2 = new SolidBrush(Color.FromArgb(150, 255, 255, 255)))
        {
            g.DrawString("test backdrop (not part of the app)", f2, tb2, 34, r.Height - 34);
        }
    }

    [STAThread]
    static void Main(string[] args)
    {
        // Per-Monitor V2 so Windows does not bitmap-virtualize this window on a 175% monitor.
        try { if (!SetProcessDpiAwarenessContext(new IntPtr(-4))) SetProcessDPIAware(); } catch { try { SetProcessDPIAware(); } catch { } }
        int x = 100, y = 100, w = 900, h = 600, ms = 5000;
        string label = "Cat cursor Lite";
        if (args.Length >= 5)
        {
            int.TryParse(args[0], out x); int.TryParse(args[1], out y);
            int.TryParse(args[2], out w); int.TryParse(args[3], out h);
            int.TryParse(args[4], out ms);
        }
        if (args.Length >= 6) label = args[5];
        Application.Run(new Backdrop(x, y, w, h, ms, label));
    }
}