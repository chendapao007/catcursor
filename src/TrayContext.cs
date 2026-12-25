// Cat cursor Lite - tray application context: mirrors the Electron main process
// (tray menu, settings, per-display overlays, 16 ms pointer polling, global hook -> cat).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace CatCursorLite
{
    class TrayContext : ApplicationContext
    {
        const string AppName = "猫猫指针";

        static readonly string ExePath = Application.ExecutablePath;
        static readonly string BaseDir = AppDomain.CurrentDomain.BaseDirectory;
        static readonly string WebDir = Path.Combine(BaseDir, "web");
        static readonly string IconPath = Path.Combine(BaseDir, "icon.ico");
        static readonly string UserDataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cat cursor lite", "WebView2");

        readonly Settings settings;
        readonly List<OverlayForm> overlays = new List<OverlayForm>();
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly bool debug;
        readonly string logPath;

        string activeKey;
        string lastKey;
        double lastX = double.NaN;
        double lastY = double.NaN;
        double lastLeftDown = -1e9;
        bool quitting;

        // 拖动窗口改大小 -> 「拔河猫」（设计稿：design\拖动窗口大小-动作设计稿.md）
        bool tugPending;            // 左键按在缩放热区上，还没拖出 8px
        bool tugActive;             // 正在拖动
        OverlayForm tugForm;
        IntPtr tugHwnd = IntPtr.Zero;
        double tugStartX, tugStartY;
        double tugPrevX, tugPrevY, tugPrevMs;
        double tugE, tugSpeed;
        int tugSector;              // 8 方向扇区：0→ 1↘ 2↓ 3↙ 4← 5↖ 6↑ 7↗（屏幕坐标，y 向下）
        double tugSentE = -1, tugSentSpeed = -1;
        int tugSentSector;

        NotifyIcon tray;
        ContextMenuStrip menu;
        MouseHook hook;
        Timer tickTimer;
        Timer debounceTimer;
        Timer quitTimer;

        public TrayContext()
        {
            logPath = Environment.GetEnvironmentVariable("CC_LOG");
            if (string.IsNullOrEmpty(logPath)) logPath = Path.Combine(Path.GetTempPath(), "catcursorlite.log");
            debug = Settings.Debug || Environment.GetEnvironmentVariable("CC_LOG") != null;

            settings = Settings.Load();
            Dbg("start lite exe=" + ExePath);

            CreateTray();

            hook = new MouseHook();
            hook.ButtonDown += OnHookButton;
            hook.ButtonUp += OnHookButtonUp;
            hook.Wheel += OnHookWheel;
            hook.HWheel += OnHookHWheel;
            hook.Error += delegate(string m) { Dbg("hook error: " + m); };
            hook.Install();
            Dbg("hook installed=" + hook.Installed);

            OverlayForm.WebDir = WebDir;
            OverlayForm.UserDataFolder = UserDataFolder;
            OverlayForm.DebugMode = debug;
            CreateOverlays();

            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;

            tickTimer = new Timer();
            tickTimer.Interval = 16;
            tickTimer.Tick += delegate { Tick(); };
            tickTimer.Start();

            SyncCursor();
            Dbg("ready. displays=" + DescribeScreens());

            SetupTestHooks();
        }

        string DescribeScreens()
        {
            Screen[] all = Screen.AllScreens;
            string s = "";
            for (int i = 0; i < all.Length; i++)
            {
                if (i > 0) s += " ";
                s += all[i].DeviceName + ":" + all[i].Bounds;
            }
            return s;
        }

        void Dbg(string s)
        {
            if (!debug) return;
            try { File.AppendAllText(logPath, DateTime.Now.ToString("HH:mm:ss.fff") + " " + s + "\r\n"); } catch { }
        }

        // ------------------------------------------------------------------
        // Tray
        // ------------------------------------------------------------------
        void CreateTray()
        {
            tray = new NotifyIcon();
            try
            {
                if (File.Exists(IconPath)) tray.Icon = new Icon(IconPath);
                else tray.Icon = Icon.ExtractAssociatedIcon(ExePath);
            }
            catch { tray.Icon = SystemIcons.Application; }
            tray.Text = AppName;
            menu = new ContextMenuStrip();
            BuildMenu();
            tray.ContextMenuStrip = menu;
            tray.MouseClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) { try { menu.Show(Cursor.Position); } catch { } }
            };
            tray.Visible = true;
        }

        static ToolStripMenuItem Item(string text, bool isChecked, EventHandler onClick)
        {
            ToolStripMenuItem it = new ToolStripMenuItem(text);
            it.Checked = isChecked;
            it.Click += onClick;
            return it;
        }

        void BuildMenu()
        {
            if (menu == null) return;
            menu.Items.Clear();
            menu.Items.Add(Item(settings.paused ? "恢复猫猫" : "暂停猫猫", false, delegate { SetSetting("paused", !settings.paused); }));
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem colour = new ToolStripMenuItem("毛色");
            colour.DropDownItems.Add(Item("黑猫", settings.coat == "black", delegate { SetSetting("coat", "black"); }));
            colour.DropDownItems.Add(Item("橘色虎斑猫", settings.coat == "orange", delegate { SetSetting("coat", "orange"); }));
            menu.Items.Add(colour);

            ToolStripMenuItem size = new ToolStripMenuItem("大小");
            size.DropDownItems.Add(Item("小", Near(settings.scale, Settings.SizeSmall), delegate { SetSetting("scale", Settings.SizeSmall); }));
            size.DropDownItems.Add(Item("中", Near(settings.scale, Settings.SizeMedium), delegate { SetSetting("scale", Settings.SizeMedium); }));
            size.DropDownItems.Add(Item("大", Near(settings.scale, Settings.SizeLarge), delegate { SetSetting("scale", Settings.SizeLarge); }));
            menu.Items.Add(size);

            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Item("音效", settings.sound, delegate { SetSetting("sound", !settings.sound); }));
            menu.Items.Add(Item("隐藏系统指针", settings.hideCursor, delegate { SetSetting("hideCursor", !settings.hideCursor); }));
            menu.Items.Add(Item("拖动窗口时使劲", settings.windowTug, delegate { SetSetting("windowTug", !settings.windowTug); }));
            menu.Items.Add(Item("开机自启", settings.autoStart, delegate { SetSetting("autoStart", !settings.autoStart); }));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Item("喵一声", false, delegate { TriggerMeow(); }));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Item("退出猫猫指针", false, delegate { QuitApp(); }));

            if (debug)
            {
                string dump = "";
                for (int i = 0; i < menu.Items.Count; i++)
                {
                    ToolStripItem it = menu.Items[i];
                    if (it is ToolStripSeparator) { dump += " | "; continue; }
                    dump += it.Text;
                    ToolStripDropDownItem dd = it as ToolStripDropDownItem;
                    if (dd != null)
                    {
                        dump += "(";
                        for (int j = 0; j < dd.DropDownItems.Count; j++)
                        {
                            if (j > 0) dump += ",";
                            dump += dd.DropDownItems[j].Text + (((dd.DropDownItems[j] is ToolStripMenuItem) && ((ToolStripMenuItem)dd.DropDownItems[j]).Checked) ? "*" : "");
                        }
                        dump += ")";
                    }
                    dump += " ";
                }
                Dbg("menu: " + dump.Trim());
            }
        }

        static bool Near(double a, double b) { return Math.Abs(a - b) < 0.01; }

// ------------------------------------------------------------------
        // Settings
        // ------------------------------------------------------------------
        void SetSetting(string key, object value)
        {
            if (key == "paused") { bool v = (bool)value; if (settings.paused == v) return; settings.paused = v; }
            else if (key == "coat") { string v = (string)value; if (settings.coat == v) return; settings.coat = v; }
            else if (key == "scale") { double v = (double)value; if (Near(settings.scale, v)) return; settings.scale = v; }
            else if (key == "sound") { bool v = (bool)value; if (settings.sound == v) return; settings.sound = v; }
            else if (key == "hideCursor") { bool v = (bool)value; if (settings.hideCursor == v) return; settings.hideCursor = v; }
            else if (key == "autoStart") { bool v = (bool)value; if (settings.autoStart == v) return; settings.autoStart = v; }
            else if (key == "windowTug") { bool v = (bool)value; if (settings.windowTug == v) return; settings.windowTug = v; }
            else return;

            Dbg("setting " + key + " = " + value);
            settings.Save();
            ApplySettings(key);
        }

        void ApplySettings(string changedKey)
        {
            BuildMenu();
            BroadcastConfig();
            if (changedKey == "autoStart") AutoStart.Set(settings.autoStart, ExePath);
            if (changedKey == "windowTug" && !settings.windowTug) CancelTug("setting off");
            if (changedKey == "paused")
            {
                if (settings.paused)
                {
                    CancelTug("paused");
                    foreach (OverlayForm f in overlays) f.HideOverlay();
                    activeKey = null;
                }
                lastKey = null;
                lastX = double.NaN;
                lastY = double.NaN;
            }
            SyncCursor();
        }

        void BroadcastConfig()
        {
            foreach (OverlayForm f in overlays)
            {
                if (f.Ready) f.SendConfig(settings.paused, settings.coat, settings.scale, settings.sound);
            }
        }

        void SyncCursor()
        {
            bool want = settings.hideCursor && !settings.paused && !quitting;
            if (want)
            {
                if (!CursorHider.IsHidden)
                {
                    int n = CursorHider.Hide();
                    Dbg("hidden " + n);
                }
            }
            else
            {
                if (CursorHider.IsHidden)
                {
                    bool ok = CursorHider.Show();
                    Dbg("shown ok=" + ok);
                }
            }
        }

        // ------------------------------------------------------------------
        // Overlays
        // ------------------------------------------------------------------
        void CreateOverlays()
        {
            DestroyOverlays();
            foreach (Screen sc in Screen.AllScreens)
            {
                OverlayForm f = new OverlayForm(sc.Bounds, sc.DeviceName, Dbg, OnOverlayReady, OnOverlayPageReady, OnOverlayFailed);
                overlays.Add(f);
                f.ShowOverlay();
                f.BeginInit();
            }
            activeKey = null;
            lastKey = null;
            lastX = double.NaN;
            lastY = double.NaN;
            Dbg("overlays created " + overlays.Count);
        }

        void DestroyOverlays()
        {
            foreach (OverlayForm f in overlays)
            {
                try { f.CloseOverlay(); } catch { }
            }
            overlays.Clear();
            activeKey = null;
            lastKey = null;
            lastX = double.NaN;
            lastY = double.NaN;
        }

        OverlayForm FindOverlay(string key)
        {
            for (int i = 0; i < overlays.Count; i++)
            {
                if (overlays[i].DisplayId == key) return overlays[i];
            }
            return null;
        }

        void OnOverlayReady(OverlayForm f)
        {
            Dbg("overlay ready " + f.DisplayId);
            if (quitting) return;
            if (!settings.paused && f.DisplayId == activeKey)
            {
                f.ShowOverlay();
                lastKey = null;
                lastX = double.NaN;
                lastY = double.NaN;
            }
            else
            {
                f.HideOverlay();
            }
        }

        // The overlay page finished loading: the shim + catAPI listeners are in place now,
        // so re-send the config and force the next tick to push the pointer again.
        void OnOverlayPageReady(OverlayForm f)
        {
            Dbg("overlay page ready " + f.DisplayId);
            if (quitting) return;
            f.SendConfig(settings.paused, settings.coat, settings.scale, settings.sound);
            if (f.DisplayId == activeKey && !settings.paused)
            {
                lastKey = null;
                lastX = double.NaN;
                lastY = double.NaN;
            }
        }

        void OnOverlayFailed(OverlayForm f)
        {
            Dbg("overlay failed; scheduled rebuild");
            ScheduleRebuild();
        }

        void OnDisplayChanged(object sender, EventArgs e)
        {
            Dbg("display settings changed");
            ScheduleRebuild();
        }

        void ScheduleRebuild()
        {
            if (quitting) return;
            if (debounceTimer == null)
            {
                debounceTimer = new Timer();
                debounceTimer.Interval = 300;
                debounceTimer.Tick += delegate
                {
                    debounceTimer.Stop();
                    if (quitting) return;
                    CreateOverlays();
                    if (!settings.paused) SyncCursor();
                };
            }
            debounceTimer.Stop();
            debounceTimer.Start();
        }

        // ------------------------------------------------------------------
        // Pointer tracking
        // ------------------------------------------------------------------
        OverlayForm Locate(Native.POINT pt, out double lx, out double ly)
        {
            OverlayForm best = null;
            long bestDist = long.MaxValue;
            for (int i = 0; i < overlays.Count; i++)
            {
                OverlayForm f = overlays[i];
                Rectangle r = f.BoundsPhysical;
                if (pt.X >= r.Left && pt.X < r.Right && pt.Y >= r.Top && pt.Y < r.Bottom)
                {
                    best = f;
                    break;
                }
                long dx = pt.X < r.Left ? (long)r.Left - pt.X : (pt.X >= r.Right ? (long)pt.X - r.Right + 1 : 0);
                long dy = pt.Y < r.Top ? (long)r.Top - pt.Y : (pt.Y >= r.Bottom ? (long)pt.Y - r.Bottom + 1 : 0);
                long d = dx * dx + dy * dy;
                if (d < bestDist) { bestDist = d; best = f; }
            }
            if (best == null) { lx = 0; ly = 0; return null; }
            float scale = best.DpiScale > 0 ? best.DpiScale : 1f;
            lx = (pt.X - best.BoundsPhysical.X) / scale;
            ly = (pt.Y - best.BoundsPhysical.Y) / scale;
            return best;
        }

        bool testPointerSet;
        int testPointerX;
        int testPointerY;

        void Tick()
        {
            if (quitting || settings.paused) return;
            if (overlays.Count == 0) return;

            Native.POINT pt;
            if (testPointerSet)
            {
                pt.X = testPointerX;
                pt.Y = testPointerY;
            }
            else if (!GetPointer(out pt)) return;
            double lx, ly;
            OverlayForm e = Locate(pt, out lx, out ly);
            if (e == null) return;

            if (e.DisplayId != activeKey)
            {
                if (activeKey != null)
                {
                    OverlayForm prev = FindOverlay(activeKey);
                    if (prev != null)
                    {
                        prev.SendLeave();
                        prev.HideOverlay();
                    }
                }
                activeKey = e.DisplayId;
                lastKey = null;
                lastX = double.NaN;
                lastY = double.NaN;
                e.ShowOverlay();
                Dbg("active display " + e.DisplayId + " " + e.BoundsPhysical + " visible=true");
            }

            if (e.Ready && e.PageReady && (lastKey != e.DisplayId || lx != lastX || ly != lastY))
            {
                lastKey = e.DisplayId;
                lastX = lx;
                lastY = ly;
                e.SendPointer(lx, ly);
            }

            // 拖动窗口改大小：「拔河猫」进度推进（也要在指针没动时跑，速度才会衰减）
            UpdateTug(pt, e);
        }

        // ------------------------------------------------------------------
        // Global mouse hook
        // ------------------------------------------------------------------
        bool GetPointer(out Native.POINT pt)
        {
            if (testPointerSet)
            {
                pt = new Native.POINT();
                pt.X = testPointerX;
                pt.Y = testPointerY;
                return true;
            }
            return Native.GetCursorPos(out pt);
        }

        void OnHookButton(string raw)
        {
            if (quitting || settings.paused) return;
            string button = raw == "L" ? "left" : raw == "R" ? "right" : raw == "M" ? "both" : raw == "X1" ? "left" : raw == "X2" ? "right" : null;
            if (button == null) return;

            Native.POINT pt;
            if (!GetPointer(out pt)) return;
            double lx, ly;
            OverlayForm e = Locate(pt, out lx, out ly);
            if (e == null) return;

            lastKey = e.DisplayId;
            lastX = lx;
            lastY = ly;
            e.SendPointer(lx, ly);

            // 「拔河猫」：左键按在窗口的缩放热区（边/角）上 → 先不发 press，等拖出 8px 再进入动作；
            // 原地松手（没拖动）在 OnHookButtonUp 里补一次普通点击，不影响原来的单击行为。
            if (raw == "L" && settings.windowTug)
            {
                ResizeHit hit = ResizeProbe.HitTest(pt.X, pt.Y);
                if (hit != null)
                {
                    tugPending = true;
                    tugActive = false;
                    tugForm = e;
                    tugHwnd = hit.Hwnd;
                    tugStartX = pt.X; tugStartY = pt.Y;
                    tugPrevX = pt.X; tugPrevY = pt.Y;
                    tugPrevMs = clock.Elapsed.TotalMilliseconds;
                    tugE = 0; tugSpeed = 0; tugSector = 0;
                    Dbg("tug pending ht=" + hit.HT + " hwnd=0x" + hit.Hwnd.ToInt64().ToString("X") + " at " + pt.X + "," + pt.Y);
                    return;
                }
            }

            e.SendPress(button, lx, ly);

            if (raw == "L")
            {
                double now = clock.Elapsed.TotalMilliseconds;
                if (now - lastLeftDown < 320)
                {
                    e.SendMeow(1);
                    lastLeftDown = -1e9;
                }
                else
                {
                    lastLeftDown = now;
                }
            }
        }

        void OnHookButtonUp(string raw)
        {
            if (raw != "L") return;
            if (quitting) return;
            if (tugActive)
            {
                EndTug("mouse up");
                return;
            }
            if (tugPending)
            {
                // 按在缩放热区上但没有拖（<8px）：当作普通左键单击，补发 press（含双击喵叫判定）
                tugPending = false;
                if (settings.paused) return;
                Native.POINT pt;
                if (!GetPointer(out pt)) return;
                double lx, ly;
                OverlayForm e = Locate(pt, out lx, out ly);
                if (e == null) return;
                lastKey = e.DisplayId;
                lastX = lx;
                lastY = ly;
                e.SendPointer(lx, ly);
                e.SendPress("left", lx, ly);
                double now = clock.Elapsed.TotalMilliseconds;
                if (now - lastLeftDown < 320)
                {
                    e.SendMeow(1);
                    lastLeftDown = -1e9;
                }
                else
                {
                    lastLeftDown = now;
                }
            }
        }

        // ------------------------------------------------------------------
        // 「拔河猫」：拖动窗口边/角改变大小（见 design\拖动窗口大小-动作设计稿.md）
        // ------------------------------------------------------------------
        bool WindowStillThere()
        {
            if (tugHwnd == IntPtr.Zero) return false;
            if (!Native.IsWindow(tugHwnd)) return false;
            if (!Native.IsWindowVisible(tugHwnd)) return false;
            if (Native.IsIconic(tugHwnd)) return false;
            return true;
        }

        void UpdateTug(Native.POINT pt, OverlayForm e)
        {
            if (!settings.windowTug)
            {
                if (tugActive || tugPending) CancelTug("disabled");
                return;
            }

            double now = clock.Elapsed.TotalMilliseconds;

            if (tugPending && !tugActive)
            {
                if (!WindowStillThere())
                {
                    tugPending = false;
                    Dbg("tug pending dropped (window gone)");
                }
                else
                {
                    double pdx = pt.X - tugStartX, pdy = pt.Y - tugStartY;
                    if (pdx * pdx + pdy * pdy > 64.0)   // 拖出 8px 才算真的在拖
                    {
                        tugPending = false;
                        tugActive = true;
                        tugE = 0; tugSpeed = 0;
                        tugSector = SectorFromVector(pdx, pdy);
                        tugPrevX = pt.X; tugPrevY = pt.Y; tugPrevMs = now;
                        tugForm = e;
                        tugSentE = 0; tugSentSector = tugSector; tugSentSpeed = 0;
                        if (tugForm != null) tugForm.SendTug("start", tugSector, 0, 0);
                        Dbg("tug start sector=" + tugSector + TugSectorNames[tugSector] + " hwnd=0x" + tugHwnd.ToInt64().ToString("X") + " overlay=" + (e != null ? e.DisplayId : "?"));
                    }
                }
            }

            if (!tugActive) return;

            if (!WindowStillThere())
            {
                EndTug("window gone");
                return;
            }

            // 拖过屏幕边界：把动作交给另一块屏的 overlay
            if (e != null && tugForm != null && e != tugForm)
            {
                try { tugForm.SendTug("end", tugSector, tugE, tugSpeed); } catch { }
                tugForm = e;
                tugForm.SendTug("start", tugSector, tugE, tugSpeed);
                tugSentE = tugE; tugSentSector = tugSector; tugSentSpeed = tugSpeed;
                Dbg("tug handover to " + e.DisplayId);
            }

            double dx = pt.X - tugStartX, dy = pt.Y - tugStartY;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            // 8 方向：用「起点 → 当前点」的位移方向选扇区（每 45° 一个），
            // 切扇区带迟滞：位移 ≥14px 且方向进入新扇区中心 ±18° 以内才切，避免在边界上来回跳
            if (dist >= 14.0)
            {
                int cand = SectorFromVector(dx, dy);
                if (cand != tugSector)
                {
                    double a = Math.Atan2(dy, dx);
                    double off = Math.Abs(NormalizeAngle(a - cand * (Math.PI / 4.0)));
                    if (off <= 0.32) tugSector = cand;
                }
            }
            double ne = dist / 190.0;          // 拖 190px 拉满
            if (ne > 1) ne = 1;
            tugE = ne;

            double dtMs = now - tugPrevMs;
            if (dtMs > 0)
            {
                double vx = pt.X - tugPrevX, vy = pt.Y - tugPrevY;
                double v = Math.Sqrt(vx * vx + vy * vy) / (dtMs / 1000.0);   // px/s
                double inst = v / 2400.0;                                     // 2400 px/s -> 1
                if (inst > 1) inst = 1;
                tugSpeed += (inst - tugSpeed) * (1.0 - Math.Exp(-dtMs / 140.0));   // EMA τ=140ms，静止时衰减到 0
                tugPrevMs = now;
            }
            tugPrevX = pt.X; tugPrevY = pt.Y;

            if (tugForm != null && (Math.Abs(tugE - tugSentE) > 0.004 || tugSector != tugSentSector || Math.Abs(tugSpeed - tugSentSpeed) > 0.02))
            {
                tugForm.SendTug("update", tugSector, tugE, tugSpeed);
                tugSentE = tugE; tugSentSector = tugSector; tugSentSpeed = tugSpeed;
            }
        }

        static readonly string[] TugSectorNames = { "→", "↘", "↓", "↙", "←", "↖", "↑", "↗" };

        static double NormalizeAngle(double a)
        {
            while (a > Math.PI) a -= Math.PI * 2.0;
            while (a < -Math.PI) a += Math.PI * 2.0;
            return a;
        }

        // 屏幕坐标（y 向下）：0=→ 1=↘ 2=↓ 3=↙ 4=← 5=↖ 6=↑ 7=↗
        static int SectorFromVector(double dx, double dy)
        {
            double a = Math.Atan2(dy, dx);
            int s = (int)Math.Round(a / (Math.PI / 4.0));
            s = ((s % 8) + 8) % 8;
            return s;
        }

        void EndTug(string reason)
        {
            if (!tugActive) return;
            tugActive = false;
            tugPending = false;
            OverlayForm f = tugForm;
            tugForm = null;
            if (f != null) f.SendTug("end", tugSector, tugE, tugSpeed);
            Dbg("tug end (" + reason + ") e=" + tugE.ToString("0.00") + " speed=" + tugSpeed.ToString("0.00") + " sector=" + tugSector + TugSectorNames[tugSector]);
        }

        void CancelTug(string reason)
        {
            tugPending = false;
            if (tugActive) EndTug(reason);
        }

        void OnHookWheel(int delta)
        {
            if (quitting || settings.paused || delta == 0) return;
            Native.POINT pt;
            if (!GetPointer(out pt)) return;
            double lx, ly;
            OverlayForm e = Locate(pt, out lx, out ly);
            if (e == null) return;
            e.SendScroll(0, delta / 120.0 * 100);
        }

        void OnHookHWheel(int delta)
        {
            if (quitting || settings.paused || delta == 0) return;
            Native.POINT pt;
            if (!GetPointer(out pt)) return;
            double lx, ly;
            OverlayForm e = Locate(pt, out lx, out ly);
            if (e == null) return;
            e.SendScroll(delta / 120.0 * 100, 0);
        }

        void TriggerMeow()
        {
            if (settings.paused || quitting) return;
            Native.POINT pt;
            if (!GetPointer(out pt)) return;
            double lx, ly;
            OverlayForm e = Locate(pt, out lx, out ly);
            if (e != null) e.SendMeow(1);
        }

        // ------------------------------------------------------------------
        // Quit / test hooks
        // ------------------------------------------------------------------
        public void QuitApp()
        {
            if (quitting) return;
            quitting = true;
            Dbg("quitting");
            try { if (tickTimer != null) tickTimer.Stop(); } catch { }
            try { if (debounceTimer != null) debounceTimer.Stop(); } catch { }
            try { if (quitTimer != null) quitTimer.Stop(); } catch { }
            try { hook.Dispose(); } catch { }
            try { SystemEvents.DisplaySettingsChanged -= OnDisplayChanged; } catch { }
            try { CancelTug("quit"); } catch { }
            try { if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; } } catch { }
            try { DestroyOverlays(); } catch { }
            try { bool ok = CursorHider.Show(); Dbg("cursor restored ok=" + ok); } catch { }
            try { ExitThread(); } catch { }
        }

        void SetupTestHooks()
        {
            string tp = Environment.GetEnvironmentVariable("CC_TEST_POINTER");
            if (!string.IsNullOrEmpty(tp))
            {
                string[] parts = tp.Split(',');
                int tx, ty;
                if (parts.Length == 2 && int.TryParse(parts[0], out tx) && int.TryParse(parts[1], out ty))
                {
                    testPointerSet = true;
                    testPointerX = tx;
                    testPointerY = ty;
                    Dbg("test pointer override " + tp);
                }
            }

            string q = Environment.GetEnvironmentVariable("CC_TEST_QUIT_MS");
            int ms;
            if (!string.IsNullOrEmpty(q) && int.TryParse(q, out ms) && ms > 0)
            {
                quitTimer = new Timer();
                quitTimer.Interval = ms;
                quitTimer.Tick += delegate { quitTimer.Stop(); Dbg("test quit"); QuitApp(); };
                quitTimer.Start();
            }

            string tg = Environment.GetEnvironmentVariable("CC_TEST_TOGGLE_MS");
            if (!string.IsNullOrEmpty(tg) && int.TryParse(tg, out ms) && ms > 0)
            {
                Timer t = new Timer();
                t.Interval = ms;
                t.Tick += delegate
                {
                    t.Stop();
                    if (activeKey == null) { Dbg("test toggle: no active overlay"); return; }
                    OverlayForm e = FindOverlay(activeKey);
                    if (e == null) return;
                    e.HideOverlay();
                    Dbg("test toggle: hidden " + e.DisplayId);
                    Timer t2 = new Timer();
                    t2.Interval = 450;
                    t2.Tick += delegate
                    {
                        t2.Stop();
                        e.ShowOverlay();
                        lastKey = null;
                        lastX = double.NaN;
                        lastY = double.NaN;
                        Dbg("test toggle: shown again " + e.DisplayId + " ready=" + e.Ready);
                    };
                    t2.Start();
                };
                t.Start();
            }

            string wh = Environment.GetEnvironmentVariable("CC_TEST_WHEEL_MS");
            if (!string.IsNullOrEmpty(wh) && int.TryParse(wh, out ms) && ms > 0)
            {
                Timer tw = new Timer();
                tw.Interval = ms;
                tw.Tick += delegate
                {
                    tw.Stop();
                    Dbg("test wheel: 120");
                    OnHookWheel(120);
                };
                tw.Start();
            }

            string pr = Environment.GetEnvironmentVariable("CC_TEST_PRESS_MS");
            if (!string.IsNullOrEmpty(pr) && int.TryParse(pr, out ms) && ms > 0)
            {
                Timer t = new Timer();
                t.Interval = ms;
                t.Tick += delegate
                {
                    t.Stop();
                    Dbg("test press: left");
                    OnHookButton("L");
                    Timer t2 = new Timer();
                    t2.Interval = 120;
                    t2.Tick += delegate
                    {
                        t2.Stop();
                        Dbg("test press: left again (double click -> meow)");
                        OnHookButton("L");
                        Timer t3 = new Timer();
                        t3.Interval = 300;
                        t3.Tick += delegate
                        {
                            t3.Stop();
                            Dbg("test press: wheel 120");
                            OnHookWheel(120);
                        };
                        t3.Start();
                    };
                    t2.Start();
                };
                t.Start();
            }

            // 合成一段「拔河」消息序列（不经过真实鼠标/窗口，只验证 overlay 页面侧的动作与过渡）
            string ttug = Environment.GetEnvironmentVariable("CC_TEST_TUG_MS");
            if (!string.IsNullOrEmpty(ttug) && int.TryParse(ttug, out ms) && ms > 0
                && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CC_TEST_TUG_DRAG")))
            {
                Timer tt = new Timer();
                tt.Interval = ms;
                tt.Tick += delegate
                {
                    tt.Stop();
                    Dbg("test tug: synthetic sequence scheduled");
                    RunTestTugSequence();
                };
                tt.Start();
            }

            // 虚拟指针拖动：走完整的宿主链路（ResizeProbe 命中真实窗口边 → pending → 拖出 8px → active → 松手），
            // 但不注入真实鼠标事件。CC_TEST_TUG_DRAG="x,y,dx,steps,stepMs,holdMs[,dy]"，触发时间为 CC_TEST_TUG_MS（默认 2500）。
            string tugDrag = Environment.GetEnvironmentVariable("CC_TEST_TUG_DRAG");
            if (!string.IsNullOrEmpty(tugDrag))
            {
                string[] dp = tugDrag.Split(',');
                int tx, ty, ddx, dsteps, dstepMs, dholdMs, ddy = 0;
                if (dp.Length >= 6 && int.TryParse(dp[0], out tx) && int.TryParse(dp[1], out ty) &&
                    int.TryParse(dp[2], out ddx) && int.TryParse(dp[3], out dsteps) &&
                    int.TryParse(dp[4], out dstepMs) && int.TryParse(dp[5], out dholdMs) && dsteps > 0 &&
                    (dp.Length < 7 || int.TryParse(dp[6], out ddy)))
                {
                    testDragX = tx; testDragY = ty; testDragDx = ddx; testDragDy = ddy; testDragSteps = dsteps;
                    testDragStepMs = dstepMs; testDragHoldMs = dholdMs;
                    int trigMs = 2500;
                    string tt0 = Environment.GetEnvironmentVariable("CC_TEST_TUG_MS");
                    if (!string.IsNullOrEmpty(tt0) && int.TryParse(tt0, out ms) && ms > 0) trigMs = ms;
                    Timer td = new Timer();
                    td.Interval = trigMs;
                    td.Tick += delegate { td.Stop(); td.Dispose(); StartTestTugDrag(); };
                    td.Start();
                }
            }
        }

        int testDragX, testDragY, testDragDx, testDragDy, testDragSteps, testDragStepMs, testDragHoldMs;

        void StartTestTugDrag()
        {
            testPointerSet = true;
            testPointerX = testDragX;
            testPointerY = testDragY;
            Dbg("test drag: virtual pointer at " + testDragX + "," + testDragY);
            Timer wait0 = new Timer();
            wait0.Interval = 260;
            wait0.Tick += delegate
            {
                wait0.Stop();
                wait0.Dispose();
                Dbg("test drag: button down at " + testPointerX + "," + testPointerY);
                OnHookButton("L");
                Timer mv = new Timer();
                mv.Interval = testDragStepMs;
                int i = 0;
                mv.Tick += delegate
                {
                    mv.Stop();
                    i++;
                    testPointerX = testDragX + (int)Math.Round((double)testDragDx * i / testDragSteps);
                    testPointerY = testDragY + (int)Math.Round((double)testDragDy * i / testDragSteps);
                    if (i >= testDragSteps)
                    {
                        mv.Dispose();
                        Dbg("test drag: reached " + testDragDx + "," + testDragDy + "px, holding " + testDragHoldMs + "ms");
                        Timer hold = new Timer();
                        hold.Interval = testDragHoldMs;
                        hold.Tick += delegate
                        {
                            hold.Stop();
                            hold.Dispose();
                            Dbg("test drag: button up at " + testPointerX + "," + testPointerY);
                            OnHookButtonUp("L");
                        };
                        hold.Start();
                    }
                    else
                    {
                        mv.Start();
                    }
                };
                mv.Start();
            };
            wait0.Start();
        }

        void RunTestTugSequence()
        {
            if (activeKey == null) { Dbg("test tug: no active overlay"); return; }
            OverlayForm f = FindOverlay(activeKey);
            if (f == null) return;
            testTugSector = 0;
            string ts = Environment.GetEnvironmentVariable("CC_TEST_TUG_SECTOR");
            int sv;
            if (!string.IsNullOrEmpty(ts) && int.TryParse(ts, out sv)) testTugSector = ((sv % 8) + 8) % 8;
            Dbg("test tug: start e=0.15 sector=" + testTugSector);
            f.SendTug("start", testTugSector, 0.15, 0.4);
            ChainTestTug(f, 0);
        }

        int testTugSector = 0;

        void ChainTestTug(OverlayForm f, int i)
        {
            int[] wait = { 180, 180, 180, 460, 400 };
            double[] ev = { 0.45, 0.75, 1.0, 1.0, 1.0 };
            double[] sp = { 0.6, 0.8, 0.95, 0.4, 0.3 };
            if (i >= wait.Length) return;
            Timer t = new Timer();
            t.Interval = wait[i];
            t.Tick += delegate
            {
                t.Stop();
                t.Dispose();
                if (i == wait.Length - 1)
                {
                    f.SendTug("end", testTugSector, ev[i], sp[i]);
                    Dbg("test tug: end");
                }
                else
                {
                    f.SendTug("update", testTugSector, ev[i], sp[i]);
                    Dbg("test tug: update e=" + ev[i] + " speed=" + sp[i]);
                    ChainTestTug(f, i + 1);
                }
            };
            t.Start();
        }

        protected override void Dispose(bool disposing)
        {
            try { CursorHider.Show(); } catch { }
            try { if (hook != null) hook.Dispose(); } catch { }
            try { SystemEvents.DisplaySettingsChanged -= OnDisplayChanged; } catch { }
            try { if (tray != null) { tray.Visible = false; tray.Dispose(); } } catch { }
            base.Dispose(disposing);
        }
    }
}