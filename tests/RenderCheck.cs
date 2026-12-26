using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using CatCursorLite;

// Exercise the production WebView2/Win32 path, but never show the HWND.
class RenderCheck : OverlayForm
{
    int frames;
    RenderCheck() : base(new Rectangle(0, 0, 1280, 720), "test", Console.WriteLine,
        null, f => { f.SendConfig(false, "black", 0.95, false); f.ShowOverlay(); }, null) {}

    protected override void OnPresented() { frames++; }

    [STAThread]
    static int Main(string[] args)
    {
        WebDir = Path.GetFullPath(args[0]);
        UserDataFolder = Path.GetFullPath(args[1]);
        DebugMode = true;
        var sw = Stopwatch.StartNew();
        RenderCheck w = new RenderCheck();
        bool played = false;
        w.BeginInit();
        Timer timer = new Timer { Interval = 16 };
        timer.Tick += delegate {
            if (sw.ElapsedMilliseconds > 16000 || w.frames >= 160)
            {
                timer.Stop();
                w.CloseOverlay();
                Application.ExitThread();
                return;
            }
            if (!w.PageReady) return;
            w.SendPointer(w.frames < 30 ? 480 : 20, 200);
            if (w.frames == 10) w.SendPress("left", 480, 200);
            if (w.frames == 20) w.SendScroll(0, 120);
            if (!played && w.frames >= 60)
            {
                played = true;
                w.SendConfig(false, "calico", 1.25, false, "52,45,33,93,26");
            }
            w.RequestFrame();
        };
        timer.Start();
        Application.Run();
        Console.WriteLine("Hidden frames presented: " + w.frames + " in " + sw.ElapsedMilliseconds + " ms");
        return played && w.frames == 160 ? 0 : 1;
    }
}
