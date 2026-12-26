// Only the cat sprite is visible. The browser has a separate, hidden parent.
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
        public Action<OverlayForm, int, int> BallPosition;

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

        Form renderer;
        CoreWebView2Controller controller;
        CoreWebView2SharedBuffer buffer;
        SpriteSurface surface;
        bool active, pending, failed;
        int generation;
        CoreWebView2 core;
        public bool ShownOnScreen { get; private set; }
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
            Bounds = new Rectangle(bounds.Location, new Size(1, 1));
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.Style |= 0x08000000; // WS_DISABLED: the host is display-only.
                cp.ExStyle |= Native.WS_EX_TRANSPARENT | Native.WS_EX_LAYERED | Native.WS_EX_NOACTIVATE |
                              Native.WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void WndProc(ref Message m)
        {
            // Layered + transparent handles cross-process clicks. These are
            // fallbacks for direct hit tests and activation requests.
            if (m.Msg == Native.WM_NCHITTEST) { m.Result = new IntPtr(-1); return; } // HTTRANSPARENT
            if (m.Msg == 0x0021) { m.Result = new IntPtr(3); return; } // WM_MOUSEACTIVATE / MA_NOACTIVATE
            base.WndProc(ref m);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Only UpdateLayeredWindow presents completed frames.
        }

        void Log(string s)
        {
            if (log != null) log("[" + DisplayId + "] " + s);
        }

        public void ShowOverlay()
        {
            if (closed || IsDisposed || !PageReady) return;
            active = true;
        }

        public void RequestFrame()
        {
            if (!active || pending || !PageReady || closed) return;
            pending = true;
            Post("{\"ch\":\"cc:frame\",\"data\":" + generation + "}");
        }

        public void HideOverlay()
        {
            active = pending = false;
            generation++;
            if (IsHandleCreated) Native.ShowWindow(Handle, Native.SW_HIDE);
            ShownOnScreen = false;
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
                renderer = new Form { ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.None,
                    StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(BoundsPhysical.Location, new Size(1, 1)) };

                CoreWebView2EnvironmentOptions opts = new CoreWebView2EnvironmentOptions(BrowserArgs + ExtraBrowserArgs());
                CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, UserDataFolder, opts);
                if (closed) return;

                int side = (int)Math.Ceiling(320 * Math.Min(DpiScale, 2f));
                surface = new SpriteSurface(side);
                buffer = env.CreateSharedBuffer((ulong)surface.Bytes);
                CoreWebView2Controller c = await env.CreateCoreWebView2ControllerAsync(renderer.Handle);
                if (closed) { try { c.Close(); } catch { } return; }
                controller = c;

                controller.IsVisible = false;
                controller.Bounds = new Rectangle(0, 0, side, side);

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
                Log("sprite ready side=" + side + " scale=" + DpiScale + " bounds=" + BoundsPhysical);
                if (onReady != null) onReady(this);
            }
            catch (Exception ex)
            {
                Log("INIT ERROR " + ex.ToString());
                Fail();
            }
        }

        void OnNavCompleted(object sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            Log("nav completed success=" + e.IsSuccess);
            if (closed) return;
            if (!e.IsSuccess) { Fail(); return; }
            string meta = "{\"side\":" + surface.Side + ",\"dpi\":" + F(DpiScale) +
                ",\"width\":" + BoundsPhysical.Width + ",\"height\":" + BoundsPhysical.Height + "}";
            try { core.PostSharedBufferToScript(buffer, CoreWebView2SharedBufferAccess.ReadWrite, meta); }
            catch (Exception ex) { Log("shared buffer error " + ex.Message); Fail(); }
        }

        void OnProcessFailed(object sender, CoreWebView2ProcessFailedEventArgs e)
        {
            if (closed) return;
            Log("process failed " + e.ProcessFailedKind + " reason=" + e.Reason);
            // GPU/utility processes recover independently. Rebuilding every screen
            // for these events would tear down otherwise healthy animations.
            if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited ||
                e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited) Fail();
        }

        void Fail()
        {
            if (closed || failed) return;
            failed = true;
            PageReady = false;
            HideOverlay();
            if (onFailed != null) onFailed(this);
        }

        void OnWebMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            if (closed || failed) return;
            string json = e.WebMessageAsJson;
            if (json == "\"sprite-ready\"")
            {
                PageReady = true;
                if (onPageReady != null) onPageReady(this);
                return;
            }
            if (!json.StartsWith("\"frame:", StringComparison.Ordinal))
            {
                if (DebugMode) Log("web: " + json);
                return;
            }
            string[] parts = json.Trim('"').Split(':');
            int id, x, y;
            if (parts.Length < 2 || !int.TryParse(parts[1], out id) || id != generation || !pending) return;
            pending = false;
            if (!active || (parts.Length != 4 && parts.Length != 6) ||
                !int.TryParse(parts[2], out x) || !int.TryParse(parts[3], out y)) return;
            if (x <= -surface.Side || y <= -surface.Side || x >= BoundsPhysical.Width || y >= BoundsPhysical.Height) return;
            if (!surface.Present(Handle, buffer.Buffer, BoundsPhysical, x, y))
            {
                Log("UpdateLayeredWindow failed " + System.Runtime.InteropServices.Marshal.GetLastWin32Error());
                return;
            }
            OnPresented();
            int bx, by;
            if (parts.Length == 6 && BallPosition != null && int.TryParse(parts[4], out bx) &&
                int.TryParse(parts[5], out by)) BallPosition(this, bx, by);
        }

        protected virtual void OnPresented()
        {
            if (!ShownOnScreen)
            {
                ShownOnScreen = Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
                Log("first sprite shown=" + ShownOnScreen);
            }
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

        public void SendPointer(double x, double y, bool held = false, bool interrupt = false)
        {
            Post("{\"ch\":\"cc:pointer\",\"data\":{\"x\":" + F(x) + ",\"y\":" + F(y) +
                 ",\"held\":" + (held ? "true" : "false") +
                 ",\"interrupt\":" + (interrupt ? "true" : "false") + "}}");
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

        public void SendConfig(bool paused, string coat, double scale, bool sound, string mood = "auto")
        {
            Post("{\"ch\":\"cc:config\",\"data\":{\"paused\":" + (paused ? "true" : "false") +
                 ",\"coat\":\"" + coat + "\",\"scale\":" + F(scale) +
                 ",\"mood\":\"" + mood + "\",\"sound\":" + (sound ? "true" : "false") + "}}");
        }

        public void CloseOverlay()
        {
            if (closed) return;
            if (IsHandleCreated) HideOverlay();
            closed = true;
            Ready = false;
            PageReady = false;
            try { if (controller != null) controller.Close(); } catch { }
            controller = null;
            if (renderer != null) renderer.Dispose();
            if (buffer != null) buffer.Dispose();
            if (surface != null) surface.Dispose();
            try { Close(); } catch { }
            try { Dispose(); } catch { }
        }
    }
}
