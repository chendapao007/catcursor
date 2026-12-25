// Cat cursor Lite - one transparent, click-through overlay window per display,
// hosting the original cat_lib.js animation engine inside WebView2 (composition mode).
using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace CatCursorLite
{
    class OverlayForm : Form
    {
        public static string WebDir;
        public static string UserDataFolder;
        public static bool DebugMode;

        const string BrowserArgs =
            "--disable-background-timer-throttling --disable-renderer-backgrounding " +
            "--disable-backgrounding-occluded-windows --disable-features=CalculateNativeWinOcclusion " +
            // Same as the Electron build: the overlay is click-through and never gets a user gesture,
            // so WebAudio (sound.js) would stay "suspended" forever without this switch.
            "--autoplay-policy=no-user-gesture-required";

        static string ExtraBrowserArgs()
        {
            // Test hook: lets a diagnostic run add Chromium switches (e.g. --remote-debugging-port=9333).
            string e = Environment.GetEnvironmentVariable("CC_TEST_WEBVIEW_ARGS");
            return string.IsNullOrEmpty(e) ? "" : " " + e;
        }

        public string DisplayId;
        public Rectangle BoundsPhysical { get; private set; }
        public float DpiScale = 1f;
        public bool Ready;
        public bool PageReady;

        Action<string> log;
        Action<OverlayForm> onReady;
        Action<OverlayForm> onPageReady;
        Action<OverlayForm> onFailed;

        DComp.Device dcomp;
        CoreWebView2CompositionController controller;
        CoreWebView2 core;
        bool shown;
        bool closed;

        public OverlayForm(Rectangle bounds, string displayId, Action<string> log, Action<OverlayForm> onReady, Action<OverlayForm> onPageReady, Action<OverlayForm> onFailed)
        {
            this.log = log;
            this.onReady = onReady;
            this.onPageReady = onPageReady;
            this.onFailed = onFailed;
            DisplayId = displayId;
            BoundsPhysical = bounds;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            MinimizeBox = false;
            MaximizeBox = false;
            ControlBox = false;
            Text = "猫猫指针透明层";
            Bounds = bounds;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                // layered + transparent = click-through; nor redirection bitmap = DWM composites the
                // DirectComposition visual tree (per-pixel alpha) straight onto the desktop.
                cp.ExStyle |= Native.WS_EX_TRANSPARENT | Native.WS_EX_LAYERED | Native.WS_EX_NOACTIVATE |
                              Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOREDIRECTIONBITMAP;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Content comes from the WebView2 composition visual; never paint with GDI.
        }

        void Log(string s)
        {
            if (log != null) log("[" + DisplayId + "] " + s);
        }

        public void ShowOverlay()
        {
            if (closed || IsDisposed) return;
            IntPtr h = Handle;
            try
            {
                Native.SetWindowPos(h, Native.HWND_TOPMOST, BoundsPhysical.X, BoundsPhysical.Y, BoundsPhysical.Width, BoundsPhysical.Height,
                    Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER | Native.SWP_SHOWWINDOW);
                shown = true;
            }
            catch (Exception ex) { Log("show error " + ex.Message); }
        }

        public void HideOverlay()
        {
            if (closed || IsDisposed) return;
            try { Native.ShowWindow(Handle, Native.SW_HIDE); } catch { }
            shown = false;
        }

        public void BeginInit()
        {
            InitAsync();
        }

        async void InitAsync()
        {
            try
            {
                IntPtr h = Handle;
                uint dpi = Native.GetDpiForWindow(h);
                DpiScale = dpi > 0 ? dpi / 96f : 1f;
                dcomp = DComp.Create(h);
                Log("dcomp ok dpi=" + dpi + " exstyle=0x" + Native.GetWindowLong(h, Native.GWL_EXSTYLE).ToString("X8"));

                CoreWebView2EnvironmentOptions opts = new CoreWebView2EnvironmentOptions(BrowserArgs + ExtraBrowserArgs());
                CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, UserDataFolder, opts);
                if (closed) return;

                CoreWebView2CompositionController c = await env.CreateCoreWebView2CompositionControllerAsync(h);
                if (closed) { try { c.Close(); } catch { } return; }
                controller = c;

                controller.DefaultBackgroundColor = Color.FromArgb(0, 0, 0, 0);
                controller.RasterizationScale = DpiScale;
                // Observed semantics: controller.Bounds takes physical pixels of the host window;
                // the page viewport in CSS px = Bounds / RasterizationScale (devicePixelRatio = RasterizationScale).
                controller.Bounds = new Rectangle(0, 0, Math.Max(1, BoundsPhysical.Width), Math.Max(1, BoundsPhysical.Height));
                int cw = Math.Max(1, (int)Math.Round(BoundsPhysical.Width / DpiScale));
                int ch = Math.Max(1, (int)Math.Round(BoundsPhysical.Height / DpiScale));
                controller.RootVisualTarget = dcomp.visualObject;
                controller.IsVisible = true;
                dcomp.Commit();

                core = controller.CoreWebView2;
                CoreWebView2Settings st = core.Settings;
                st.AreDefaultContextMenusEnabled = false;
                st.AreDefaultScriptDialogsEnabled = false;
                st.IsStatusBarEnabled = false;
                st.IsZoomControlEnabled = false;
                st.IsBuiltInErrorPageEnabled = false;
                st.IsSwipeNavigationEnabled = false;
                st.IsPinchZoomEnabled = false;
                st.IsPasswordAutosaveEnabled = false;
                st.IsGeneralAutofillEnabled = false;
                st.AreDevToolsEnabled = DebugMode;
                core.WebMessageReceived += OnWebMessage;
                core.NavigationCompleted += OnNavCompleted;
                core.ProcessFailed += OnProcessFailed;

                string shim = File.ReadAllText(Path.Combine(WebDir, "shim.js"));
                await core.AddScriptToExecuteOnDocumentCreatedAsync(shim);
                if (closed) return;

                core.Navigate(new Uri(Path.Combine(WebDir, "overlay.html")).AbsoluteUri);
                Ready = true;
                Log("overlay ready css=" + cw + "x" + ch + " scale=" + DpiScale + " bounds=" + BoundsPhysical);
                if (onReady != null) onReady(this);
            }
            catch (Exception ex)
            {
                Log("INIT ERROR " + ex.ToString());
            }
        }

        void OnNavCompleted(object sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            Log("nav completed success=" + e.IsSuccess);
            if (!e.IsSuccess || closed) return;
            PageReady = true;
            if (onPageReady != null) onPageReady(this);
        }

        void OnProcessFailed(object sender, CoreWebView2ProcessFailedEventArgs e)
        {
            Log("process failed " + e.ProcessFailedKind + " reason=" + e.Reason);
            if (onFailed != null) onFailed(this);
        }

        void OnWebMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            if (!DebugMode) return;
            try { Log("web: " + e.WebMessageAsJson); } catch { }
        }

        static string F(double v)
        {
            return Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture);
        }

        void Post(string json)
        {
            if (!Ready || closed || core == null) return;
            try { core.PostWebMessageAsJson(json); } catch { }
        }

        public void SendPointer(double x, double y)
        {
            Post("{\"ch\":\"cc:pointer\",\"data\":{\"x\":" + F(x) + ",\"y\":" + F(y) + "}}");
        }

        public void SendLeave()
        {
            Post("{\"ch\":\"cc:leave\"}");
        }

        public void SendPress(string button, double x, double y)
        {
            Post("{\"ch\":\"cc:press\",\"data\":{\"button\":\"" + button + "\",\"x\":" + F(x) + ",\"y\":" + F(y) + "}}");
        }

        public void SendScroll(double dx, double dy)
        {
            Post("{\"ch\":\"cc:scroll\",\"data\":{\"dx\":" + F(dx) + ",\"dy\":" + F(dy) + "}}");
        }

        public void SendMeow(int loud)
        {
            Post("{\"ch\":\"cc:meow\",\"data\":{\"loud\":" + loud + "}}");
        }

        // 「拔河猫」：拖动窗口改大小（phase = start / update / end；sector = 8 方向扇区 0..7：0→ 1↘ 2↓ 3↙ 4← 5↖ 6↑ 7↗）
        public void SendTug(string phase, int sector, double e, double speed)
        {
            Post("{\"ch\":\"cc:tug\",\"data\":{\"phase\":\"" + phase + "\",\"sector\":" + sector +
                 ",\"e\":" + F(e) + ",\"speed\":" + F(speed) + "}}");
        }

        public void SendConfig(bool paused, string coat, double scale, bool sound)
        {
            Post("{\"ch\":\"cc:config\",\"data\":{\"paused\":" + (paused ? "true" : "false") +
                 ",\"coat\":\"" + coat + "\",\"scale\":" + F(scale) +
                 ",\"sound\":" + (sound ? "true" : "false") + "}}");
        }

        public void CloseOverlay()
        {
            if (closed) return;
            closed = true;
            Ready = false;
            PageReady = false;
            try { if (controller != null) controller.Close(); } catch { }
            controller = null;
            try { if (dcomp != null) dcomp.Dispose(); } catch { }
            dcomp = null;
            try { Close(); } catch { }
            try { Dispose(); } catch { }
        }
    }
}