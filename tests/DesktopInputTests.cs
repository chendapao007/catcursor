using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using CatCursorLite;

// No tray app, desktop input injection, WebView2 initialization or user settings.
class DesktopInputTests : OverlayForm
{
    DesktopInputTests() : base(new Rectangle(0, 0, 100, 100), "test", null, null, null, null) {}

    internal static void Check(bool ok, string what)
    {
        if (!ok) throw new Exception(what);
        Console.WriteLine("PASS " + what);
    }

    [DllImport("user32.dll")]
    static extern bool IsWindowEnabled(IntPtr hwnd);
    [DllImport("user32.dll")]
    static extern bool GetIconInfo(IntPtr cursor, out CatCursor.Info info);
    [DllImport("user32.dll")]
    static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr cursor, int width, int height,
        uint step, IntPtr background, uint flags);

    static void CheckCatCursors()
    {
        uint[] ids = {32644, 32645, 32642, 32643, 32646};
        using (Bitmap sample = new Bitmap(800, 400, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
        {
            using (Graphics g = Graphics.FromImage(sample))
            {
                g.Clear(Color.FromArgb(41, 42, 53));
                g.FillRectangle(Brushes.White, 0, 200, 800, 200);
                for (int i = 0; i < ids.Length; i++)
                {
                    if (Array.IndexOf(CatCursor.Ids, ids[i]) < 0) throw new Exception("missing direction");
                    for (int row = 0; row < 2; row++)
                    {
                        IntPtr cursor = CatCursor.Create(ids[i], row == 1);
                        if (cursor == IntPtr.Zero) throw new Exception("cursor creation failed");
                        try
                        {
                            CatCursor.Info info;
                            if (!GetIconInfo(cursor, out info)) throw new Exception("unreadable cursor");
                            try
                            {
                                using (Bitmap color = Image.FromHbitmap(info.color))
                                    if (info.isIcon != 0 || info.x * 2 != color.Width || info.y * 2 != color.Height)
                                        throw new Exception("hotspot mismatch");
                            }
                            finally { CatCursor.DeleteObject(info.color); CatCursor.DeleteObject(info.mask); }
                            using (Bitmap detail = CatCursor.Draw(ids[i], row == 1, 120))
                                g.DrawImageUnscaled(detail, i*160+20, row*200+5);
                            IntPtr dc = g.GetHdc();
                            try
                            {
                                if (!DrawIconEx(dc, i*160+60, row*200+140, cursor, 40, 40, 0, IntPtr.Zero, 3))
                                    throw new Exception("draw failed");
                            }
                            finally { g.ReleaseHdc(dc); }
                        }
                        finally { Native.DestroyCursor(cursor); }
                    }
                }
            }
            string path = Environment.GetEnvironmentVariable("CC_TEST_CURSOR_SHEET");
            if (!string.IsNullOrEmpty(path)) sample.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            Check(sample.GetPixel(60, 140).R == 41 && sample.GetPixel(60, 340).R == 255 &&
                sample.GetPixel(80, 160).R < 32, "native cursor transparency and black silhouette");
        }
        Check(true, "5 cat cursor directions x 2 states, centered hotspots");
    }

    [STAThread]
    static void Main()
    {
        var toy = new IdleCursor();
        toy.Observe(-300, 700, 15);
        Check(!toy.CanMove(-300, 700, 10014) && toy.CanMove(-300, 700, 10015), "ten second idle gate");
        for (int j = 0; j < 3000; j++)
        {
            if (!toy.CanMove(-300 + j % 170, 700, 10015 + j * 16)) throw new Exception("cursor feedback");
            toy.Moved(-300 + (j + 1) % 170, 700);
        }
        Check(toy.Playing && !toy.CanMove(-300 + 3000 % 170, 701, 59000), "own moves ignored, external motion wins");
        toy.Input(59001);
        Check(toy.Interrupted && !toy.CanMove(-300 + 3000 % 170, 700, 59002), "raw motion blocks a pending animation frame");
        Check(Settings.Coats.Length == 8 && Array.TrueForAll(Settings.Coats, c => Settings.ValidCoat(c.Key) == c.Key)
              && Settings.ValidCoat("unknown") == "black", "8 coat settings and legacy fallback");
        Check(Settings.ValidMood("0,25,50,75,100") == "0,25,50,75,100"
              && Settings.ValidMood("0,0,0,0,101") == "auto"
              && Settings.ValidMood("5,6,-1,50,100") == "auto"
              && Settings.ValidMood("0,0,0") == "auto"
              && Settings.ValidMood(null) == "auto", "five mood levels and legacy fallback");
        Check(Array.IndexOf(Native.DotCursorIds, 32512u) >= 0, "ordinary pointer uses the dot");
        Check(!Array.Exists(Native.DotCursorIds, id => id >= 32642 && id <= 32646),
              "directional cursors never use black dots");
        CheckCatCursors();
        int header = IntPtr.Size == 8 ? 24 : 16;
        Check(Marshal.SizeOf(typeof(MouseInput.Header)) == header &&
              Marshal.SizeOf(typeof(MouseInput.Packet)) == header + 24 &&
              Marshal.OffsetOf(typeof(MouseInput.Packet), "buttons").ToInt32() == header + 4 &&
              Marshal.OffsetOf(typeof(MouseInput.Packet), "data").ToInt32() == header + 6, "RAWINPUT layout");
        MouseInput input = new MouseInput();
        string events = "";
        input.ButtonDown += b => events += "+" + b;
        input.ButtonUp += b => events += "-" + b;
        input.Wheel += d => events += "V" + d;
        input.HWheel += d => events += "H" + d;
        input.Dispatch(0, 0);
        input.Dispatch(1, 0);
        input.Dispatch(2, 0);
        input.Dispatch(0x0c, 0);
        input.Dispatch(0x30, 0);
        input.Dispatch(0x140, 0);
        input.Dispatch(0x400, 65416);
        input.Dispatch(0x800, 120);
        Check(events == "+L-L+R-R+M-M+X1+X2V-120H120", "buttons and signed wheel deltas");
        Check(ResizeProbe.IsShellSurface("WorkerW") && ResizeProbe.IsShellSurface("Progman") &&
              ResizeProbe.IsShellSurface("Shell_TrayWnd") && !ResizeProbe.IsShellSurface("CabinetWClass"),
              "skip desktop and taskbar, keep Explorer windows");
        for (int i = 0; i < 2; i++)
        {
            input.Start();
            IntPtr handle = input.Handle;
            input.Start();
            Check(handle != IntPtr.Zero && input.Handle == handle && !Native.IsWindowVisible(handle), "one hidden input receiver");
            input.Stop();
            Check(input.Handle == IntPtr.Zero && !Native.IsWindow(handle), "release input receiver");
        }
        using (DesktopInputTests host = new DesktopInputTests())
        {
            IntPtr h = host.Handle;
            int styles = Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE;
            Check((Native.GetWindowLong(h, Native.GWL_EXSTYLE) & styles) == styles &&
                  !IsWindowEnabled(h) && !Native.IsWindowVisible(h), "disabled transparent host before page ready");
            Message m = Message.Create(h, (int)Native.WM_NCHITTEST, IntPtr.Zero, IntPtr.Zero);
            host.WndProc(ref m);
            Check(m.Result.ToInt64() == -1, "transparent hit test");
            using (var sprite = new SpriteSurface(48))
            using (var target = new Form { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false })
            {
                Rectangle screen = new Rectangle(0, 0, 640, 480);
                IntPtr data = Marshal.AllocHGlobal(sprite.Bytes);
                try
                {
                    for (int i = 0; i < sprite.Bytes; i += 4) Marshal.WriteInt32(data, i, -1);
                    Native.RECT r;
                    Check(sprite.Present(h, data, screen, -24, 465) && Native.GetWindowRect(h, out r) &&
                          r.Left == 0 && r.Top == 465 && r.Right == 24 && r.Bottom == 480,
                          "clip sprite at left and bottom edges");
                    Native.SetWindowPos(target.Handle, Native.HWND_TOPMOST, 20, 20, 100, 100,
                        Native.SWP_SHOWWINDOW | Native.SWP_NOACTIVATE);
                    Native.POINT point = new Native.POINT { X = 55, Y = 55 };
                    Check(Native.WindowFromPoint(point) == target.Handle, "baseline test window");
                    Check(sprite.Present(h, data, screen, 40, 40), "present opaque sprite");
                    host.OnPresented();
                    Check(Native.IsWindowVisible(h) && Native.WindowFromPoint(point) == target.Handle,
                          "underlying window hit through opaque pixels");
                    for (int i = 0; i < 100; i++)
                        if (!sprite.Present(h, data, screen, 34 + i % 15, 36) ||
                            Native.WindowFromPoint(point) != target.Handle || !Native.IsWindowVisible(h))
                            throw new Exception("lost hit target on frame " + i);
                    Console.WriteLine("PASS 100 atomic moves without losing underlying hit target");
                }
                finally { Marshal.FreeHGlobal(data); }
            }
            host.CloseOverlay();
            Check(!Native.IsWindow(h), "destroy overlay on close");
        }
        TrayContext.CheckPause();
    }
}

namespace CatCursorLite
{
    partial class TrayContext
    {
        public static void CheckPause()
        {
            Settings config = new Settings { paused = true, hideCursor = false };
            // Exercise the real tracking lifecycle with hidden HWNDs, without a renderer or tray.
            using (TrayContext app = new TrayContext(config, f => { IntPtr h = f.Handle; }))
            {
                using (var trayMenu = new ContextMenuStrip())
                {
                    app.menu = trayMenu;
                    app.BuildMenu();
                    bool actions = false, coats = false, moods = false, icons = false;
                    foreach (ToolStripItem item in trayMenu.Items)
                    {
                        actions |= item.Text == "日常动作";
                        coats |= item.Text == "品种与花色";
                        moods |= item.Text == "猫咪心情";
                        icons |= item.Text == "桌面图标互动";
                    }
                    DesktopInputTests.Check(!actions && coats && moods && icons, "tray keeps coat, mood and desktop icon settings without manual actions");
                    DesktopInputTests.Check(DesktopIcons.Classify("回收站", null) == "recycle"
                        && DesktopIcons.Classify("此电脑", null) == "folder"
                        && DesktopIcons.Classify("Spotify", null) == "music"
                        && DesktopIcons.Classify("Steam", null) == "game"
                        && DesktopIcons.Classify("Google Chrome", null) == "browser"
                        && DesktopIcons.Classify("VS Code", null) == "code"
                        && DesktopIcons.Classify("photo.png", @"C:\photo.png") == "image"
                        && DesktopIcons.Classify("backup.zip", @"C:\backup.zip") == "archive"
                        && DesktopIcons.Classify("notes.txt", @"C:\notes.txt") == "file", "desktop icon classifier covers all 8 app categories");
                    var readSafe = DesktopIcons.ReadIcons();
                    DesktopInputTests.Check(readSafe != null, "desktop icon reader fails safe without throwing");
                    string recycleUri = DesktopIcons.GetIconDataUri(new DesktopIcon { Id = "shell:recycle", Name = "回收站", Category = "recycle" }, 64);
                    string pcUri = DesktopIcons.GetIconDataUri(new DesktopIcon { Id = "shell:thispc", Name = "此电脑", Category = "folder" }, 64);
                    DesktopInputTests.Check(!string.IsNullOrEmpty(recycleUri) && recycleUri.StartsWith("data:image/png;base64,")
                        && !string.IsNullOrEmpty(pcUri) && pcUri.StartsWith("data:image/png;base64,"),
                        "high-res shell icon bitmap extraction (recycle & this pc)");
                    app.menu = null;
                }
                app.StartTracking();
                app.ScheduleRebuild();
                DesktopInputTests.Check(app.overlays.Count == 0 && app.mouse.Handle == IntPtr.Zero &&
                    !app.tickTimer.Enabled && app.debounceTimer == null, "paused startup skips input and overlays");
                for (int i = 0; i < 2; i++)
                {
                    config.paused = false;
                    app.ApplySettings("paused");
                    DesktopInputTests.Check(app.tickTimer.Enabled && app.mouse.Handle != IntPtr.Zero &&
                        app.overlays.Count > 0 && app.overlays.Count == Screen.AllScreens.Length, "resume once per screen");
                    IntPtr[] handles = app.overlays.ConvertAll(f => f.Handle).ToArray();
                    var screen = app.overlays[0];
                    app.testPointerSet = true;
                    app.testPointerX = screen.BoundsPhysical.Left + 15;
                    app.testPointerY = screen.BoundsPhysical.Top + 25;
                    app.toy.Observe(app.testPointerX, app.testPointerY, app.clock.ElapsedMilliseconds-11000);
                    for (int j=0; j<400; j++)
                    {
                        int x=75 + j%40, y=120 - j%35;
                        app.ApplyBallPosition(screen, x, y);
                        Native.POINT p;
                        double lx, ly;
                        app.GetPointer(out p);
                        if (p.X != screen.BoundsPhysical.Left+x || p.Y != screen.BoundsPhysical.Top+y ||
                            app.Locate(p,out lx,out ly)!=screen || lx!=app.lastX || ly!=app.lastY)
                            throw new Exception("bad physical or DIP coordinates");
                    }
                    int hand = ++app.testPointerX;
                    app.ApplyBallPosition(screen, 150, 150);
                    DesktopInputTests.Check(app.testPointerX == hand,"one-pixel user takeover after 400 virtual pointer frames");
                    app.testPointerSet = false;
                    app.ScheduleRebuild();
                    config.paused = true;
                    app.ApplySettings("paused");
                    app.ScheduleRebuild();
                    app.CreateOverlays();
                    DesktopInputTests.Check(!app.tickTimer.Enabled && !app.debounceTimer.Enabled &&
                        app.mouse.Handle == IntPtr.Zero && app.overlays.Count == 0 &&
                        Array.TrueForAll(handles, h => !Native.IsWindow(h)), "pause cancels rebuild and destroys all windows");
                }
            }
        }
    }
}
