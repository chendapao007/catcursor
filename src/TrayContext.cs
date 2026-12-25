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
            if (changedKey == "paused")
            {
                if (settings.paused)
                {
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