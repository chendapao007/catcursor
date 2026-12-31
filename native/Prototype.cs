using System;
using System.IO;
using System.Drawing;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using SkiaSharp;

namespace CatCursorLite
{
    sealed class Prototype : Form
    {
        static readonly float[] PetScales={.72f,.95f,1.25f};
        static readonly string[] SizeLabels={"小","中","大"};
        static readonly string SizeFile=Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData),"CatNative","size.txt");
        static readonly string CoatFile=Path.Combine(Path.GetDirectoryName(SizeFile),"coat.txt");
        static readonly string PointerFile=Path.Combine(Path.GetDirectoryName(SizeFile),"pointer.txt");
        static readonly string MoodFile=Path.Combine(Path.GetDirectoryName(SizeFile),"mood.txt");
        static readonly string SoundFile=Path.Combine(Path.GetDirectoryName(SizeFile),"sound.txt");
        static readonly string TugFile=Path.Combine(Path.GetDirectoryName(SizeFile),"tug.txt");
        static readonly string PerchFile=Path.Combine(Path.GetDirectoryName(SizeFile),"perch.txt");
        static readonly string IconsFile=Path.Combine(Path.GetDirectoryName(SizeFile),"icons.txt");
        static readonly string ControlsFile=Path.Combine(Path.GetDirectoryName(SizeFile),"controls.txt");
        static readonly string MusicFile=Path.Combine(Path.GetDirectoryName(SizeFile),"music.txt");
        static readonly string PausedFile=Path.Combine(Path.GetDirectoryName(SizeFile),"paused.txt");
        static readonly string ModeFile=Path.Combine(Path.GetDirectoryName(SizeFile),"mode.txt");
        static readonly string BongoCounterFile=Path.Combine(Path.GetDirectoryName(SizeFile),"bongo-counter.txt");
        static readonly string BongoCountFile=Path.Combine(Path.GetDirectoryName(SizeFile),"bongo-count.txt");
        static readonly string BongoSoundFile=Path.Combine(Path.GetDirectoryName(SizeFile),"bongo-sound.txt");
        static readonly string BongoMirrorFile=Path.Combine(Path.GetDirectoryName(SizeFile),"bongo-mirror.txt");
        static readonly string BongoPosFile=Path.Combine(Path.GetDirectoryName(SizeFile),"bongo-pos.txt");
        const string AutoStartKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
        const string AutoStartValue="CatNative";
        int sizeIndex=1;
        int Side { get { return frame.Width; } }
        readonly Renderer render=new Renderer();
        readonly BongoRenderer bongoRender=new BongoRenderer();
        readonly BongoState bongo=new BongoState();
        readonly Motion motion;
        readonly Motion bongoMotion;
        readonly YarnCursor yarn=new YarnCursor();
        readonly SoundEngine sound=new SoundEngine();
        readonly TrayMenuRenderer menuRenderer=new TrayMenuRenderer();
        readonly BreedIconBank breedIcons=new BreedIconBank();
        readonly float[] audioBandsBuf=new float[16];
        readonly float[] bongoPrevBands=new float[16];
        Font menuFont,menuBoldFont;
        ControlProbe controlProbe;
        AudioBeatProbe audioProbe;
        SKBitmap frame;
        SpriteSurface sprite;
        SKCanvas canvas;
        readonly Stopwatch timer=Stopwatch.StartNew();
        NotifyIcon tray;
        ToolStripMenuItem statusHeaderMenu,pauseMenu,play,pointerMenu,soundMenu,tugMenu,perchMenu,iconsMenu,controlsMenu,musicMenu,autoStartMenu,meowMenu,petActions,modeMenu,modeFollowItem,modeBongoItem,bongoCounterItem,bongoMirrorItem,bongoDragItem,bongoSoundMenu,breedMenu,sizeMenu,moodMenu,interactMenu;
        double last;
        bool exit,moodDialogOpen,paused,tugEnabled=true,perchEnabled=true,iconsEnabled=true,controlsEnabled=true,musicEnabled=true,displayChanged;
        bool bongoMode,bongoCounter=true,bongoMirror,bongoDragUnlocked,bongoCountDirty,bongoDragging;
        int bongoSoundStyle=SoundEngine.BongoSoundMech;
        bool hasCustomBongoPos;
        int bongoOffsetX,bongoOffsetY;
        Point bongoDragStartCursor;
        int bongoDragStartOX,bongoDragStartOY;
        double nextBongoCountSave;
        float bongoBassEma,bongoMusicBeat;
        double bongoMusicSoundTime,bongoLastBeat;
        bool leftDownCanRetryIcon, mouseEventThisFrame;
        int pointerRestoreRetries;
        double nextPointerRestore;
        Point leftDownPos;
        int lastMeowEv,lastSwatEv,lastTugStartEv,lastTugEndEv,lastPackEv,lastUnpackEv,lastTrillEv,lastChatterEv;
        const int WM_WTSSESSION_CHANGE=0x02B1,WTS_SESSION_LOCK=7,WTS_SESSION_UNLOCK=8;
        const int WS_EX_TOPMOST=8,GW_HWNDPREV=3;
        const uint RaiseFlags=Native.SWP_NOMOVE|Native.SWP_NOSIZE|Native.SWP_NOACTIVATE|Native.SWP_NOOWNERZORDER;
        bool locked,restoreTop;
        double nextLayerCheck,retryLayer;
        IntPtr lastCover;
        [StructLayout(LayoutKind.Sequential)]
        struct MONITORINFO
        {
            public uint cbSize;
            public Native.RECT rcMonitor;
            public Native.RECT rcWork;
            public uint dwFlags;
        }
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window,int command);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Native.POINT pt,uint flags);
        [DllImport("user32.dll",CharSet=CharSet.Auto)] static extern bool GetMonitorInfo(IntPtr hMonitor,ref MONITORINFO lpmi);
        [DllImport("user32.dll",CharSet=CharSet.Auto)] static extern IntPtr FindWindow(string className,string windowName);
        [DllImport("user32.dll",CharSet=CharSet.Auto)] static extern int GetClassName(IntPtr hWnd,System.Text.StringBuilder sb,int max);
        [DllImport("wtsapi32.dll")] static extern bool WTSRegisterSessionNotification(IntPtr window,uint flags);
        [DllImport("wtsapi32.dll")] static extern bool WTSUnRegisterSessionNotification(IntPtr window);
        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint milliseconds);
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint milliseconds);
        [DllImport("user32.dll")] static extern uint MsgWaitForMultipleObjectsEx(
            uint count, IntPtr handles,uint timeout,uint mask,uint flags);
        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vKey);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);

        float SafeDpiScale()
        {
            uint dpi=Native.GetDpiForWindow(Handle);
            if(dpi==0) dpi=96;
            return Math.Min(1.48f,dpi/96f)*PetScales[sizeIndex];
        }

        static string MapLogicalButton(string raw)
        {
            if(GetSystemMetrics(23)==0) return raw; // SM_SWAPBUTTON
            if(raw=="L") return "R";
            if(raw=="R") return "L";
            return raw;
        }

        static bool PrimaryMouseDown()
        {
            int vk = GetSystemMetrics(23) != 0 ? 0x02 : 0x01; // SM_SWAPBUTTON
            return (GetAsyncKeyState(vk) & 0x8000) != 0;
        }

        static bool AnyMouseButtonDown()
        {
            return (GetAsyncKeyState(0x01) & 0x8000) != 0 ||
                   (GetAsyncKeyState(0x02) & 0x8000) != 0 ||
                   (GetAsyncKeyState(0x04) & 0x8000) != 0 ||
                   (GetAsyncKeyState(0x05) & 0x8000) != 0 ||
                   (GetAsyncKeyState(0x06) & 0x8000) != 0;
        }

        Prototype(bool verifying)
        {
            // Repeat the same incidental blinks, tail flicks and idle choices in regression runs.
            motion=verifying?new Motion(42):new Motion();
            bongoMotion=new Motion(motion);
            ResizeSurface(sizeIndex);
            ShowInTaskbar=false;
            FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;
            Bounds=new Rectangle(0,0,1,1);
            TopMost=true;
            Text="黑猫 · 原生交互版";
        }
        protected override CreateParams CreateParams {
            get {
                var p=base.CreateParams;
                p.Style|=0x08000000;
                p.ExStyle|=Native.WS_EX_NOACTIVATE|Native.WS_EX_TOOLWINDOW|Native.WS_EX_LAYERED|Native.WS_EX_TRANSPARENT;
                return p;
            }
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void WndProc(ref Message msg)
        {
            if(msg.Msg==0x84) {
                msg.Result=new IntPtr((bongoMode && bongoDragUnlocked)?1:-1);
                return;
            }
            if(msg.Msg==0x21) { msg.Result=new IntPtr(3); return; }
            if(msg.Msg==0x0201 && bongoMode && bongoDragUnlocked) { // WM_LBUTTONDOWN
                bongoDragging=true;
                bongoDragStartCursor=Cursor.Position;
                bongoDragStartOX=bongoOffsetX;
                bongoDragStartOY=bongoOffsetY;
                Capture=true;
                return;
            }
            if(msg.Msg==0x0200 && bongoDragging) { // WM_MOUSEMOVE
                Point cur=Cursor.Position;
                bongoOffsetX=bongoDragStartOX+(cur.X-bongoDragStartCursor.X);
                bongoOffsetY=bongoDragStartOY+(cur.Y-bongoDragStartCursor.Y);
                ClampBongoOffset(BongoSafeWorkArea());
                wake=true;
                return;
            }
            if(msg.Msg==0x0202 && bongoDragging) { // WM_LBUTTONUP
                bongoDragging=false;
                Capture=false;
                hasCustomBongoPos=true;
                SaveBongoPos();
                wake=true;
                return;
            }
            if(msg.Msg==0x0205 && bongoMode && bongoDragUnlocked && tray!=null) { // WM_RBUTTONUP
                tray.ContextMenuStrip.Show(Cursor.Position);
                return;
            }
            if(msg.Msg==0x0215 && bongoDragging) { // WM_CAPTURECHANGED
                bongoDragging=false;
            }
            if(msg.Msg==WM_WTSSESSION_CHANGE) {
                if(msg.WParam.ToInt32()==WTS_SESSION_LOCK) {
                    locked=true;
                    pointerRestoreRetries=0;
                    yarn.Suspend();
                    sound.SetPurr(false);
                    bongo.ClearHeld();
                    if(audioProbe!=null) audioProbe.Enabled=false;
                    CursorHider.Show();
                }
                if(msg.WParam.ToInt32()==WTS_SESSION_UNLOCK) {
                    locked=rawMotion=mouseEventThisFrame=false;
                    motion.Reset();
                    bongo.ClearHeld();
                    wake=restoreTop=true;
                    if(!paused && !bongoMode && pointerMenu!=null && pointerMenu.Checked) {
                        pointerRestoreRetries=4;
                        nextPointerRestore=timer.Elapsed.TotalSeconds+.15;
                    }
                }
            }
            base.WndProc(ref msg);
        }

        internal static Rectangle SubtractTaskbar(Rectangle monitor,Rectangle work,Rectangle? taskbar)
        {
            int left=Math.Max(monitor.Left,work.Left);
            int top=Math.Max(monitor.Top,work.Top);
            int right=Math.Min(monitor.Right,work.Right);
            int bottom=Math.Min(monitor.Bottom,work.Bottom);
            if(taskbar.HasValue) {
                Rectangle tb=taskbar.Value;
                if(!tb.IsEmpty && tb.IntersectsWith(monitor)) {
                    if(tb.Width>=monitor.Width/2 && tb.Top>=monitor.Top+monitor.Height/2)
                        bottom=Math.Min(bottom,tb.Top);
                    else if(tb.Width>=monitor.Width/2 && tb.Bottom<=monitor.Top+monitor.Height/2)
                        top=Math.Max(top,tb.Bottom);
                    else if(tb.Height>=monitor.Height/2 && tb.Left>=monitor.Left+monitor.Width/2)
                        right=Math.Min(right,tb.Left);
                    else if(tb.Height>=monitor.Height/2 && tb.Right<=monitor.Left+monitor.Width/2)
                        left=Math.Max(left,tb.Right);
                }
            }
            return Rectangle.FromLTRB(left,top,Math.Max(left+1,right),Math.Max(top+1,bottom));
        }

        Rectangle BongoSafeWorkArea()
        {
            Rectangle monitor=Screen.PrimaryScreen.Bounds;
            Rectangle work=Screen.PrimaryScreen.WorkingArea;
            IntPtr hm=MonitorFromPoint(new Native.POINT { X=0,Y=0 },1); // MONITOR_DEFAULTTOPRIMARY
            if(hm!=IntPtr.Zero) {
                var mi=new MONITORINFO { cbSize=(uint)Marshal.SizeOf(typeof(MONITORINFO)) };
                if(GetMonitorInfo(hm,ref mi)) {
                    monitor=Rectangle.FromLTRB(mi.rcMonitor.Left,mi.rcMonitor.Top,mi.rcMonitor.Right,mi.rcMonitor.Bottom);
                    work=Rectangle.FromLTRB(mi.rcWork.Left,mi.rcWork.Top,mi.rcWork.Right,mi.rcWork.Bottom);
                }
            }
            Rectangle? tb=null;
            IntPtr trayHwnd=FindWindow("Shell_TrayWnd",null);
            Native.RECT tr;
            if(trayHwnd!=IntPtr.Zero && Native.IsWindowVisible(trayHwnd) && Native.GetWindowRect(trayHwnd,out tr))
                tb=Rectangle.FromLTRB(tr.Left,tr.Top,tr.Right,tr.Bottom);
            return SubtractTaskbar(monitor,work,tb);
        }

        static bool IsTaskbarOrShellFlyout(IntPtr hwnd)
        {
            var sb=new System.Text.StringBuilder(64);
            if(GetClassName(hwnd,sb,sb.Capacity)<=0) return false;
            string cls=sb.ToString();
            return cls=="Shell_TrayWnd" || cls=="Shell_SecondaryTrayWnd" ||
                   cls=="NotifyIconOverflowWindow" || cls=="TopLevelWindowForOverflowXamlIsland" ||
                   cls=="Windows.UI.Core.CoreWindow" || cls=="TaskListThumbnailWnd";
        }

        IntPtr CoveringWindow()
        {
            Native.RECT spriteRect,r;
            if(!Native.GetWindowRect(Handle,out spriteRect)) return IntPtr.Zero;
            // Only inspect windows above this sprite. Bound the walk because
            // the shell can remove or reorder a popup during the check.
            IntPtr w=Handle;
            for(int i=0;i<32;i++) {
                w=GetWindow(w,GW_HWNDPREV);
                if(w==IntPtr.Zero || w==Handle) break;
                if(Native.IsWindowVisible(w) && !Native.IsIconic(w) && Native.GetWindowRect(w,out r) &&
                    r.Left<spriteRect.Right && r.Right>spriteRect.Left &&
                    r.Top<spriteRect.Bottom && r.Bottom>spriteRect.Top) {
                    if(bongoMode && IsTaskbarOrShellFlyout(w)) continue;
                    return w;
                }
            }
            return IntPtr.Zero;
        }

        void MaintainTopmost(double now,bool first)
        {
            if(locked || paused || moodDialogOpen || (!first && tray!=null && tray.ContextMenuStrip.Visible)) return;
            if(!first && now<nextLayerCheck && !restoreTop) return;
            nextLayerCheck=now+.15;
            bool show=first || !Native.IsWindowVisible(Handle);
            if(!show && !restoreTop && (Native.GetWindowLong(Handle,Native.GWL_EXSTYLE)&WS_EX_TOPMOST)!=0) {
                IntPtr cover=CoveringWindow();
                if(cover==IntPtr.Zero) { lastCover=IntPtr.Zero; return; }
                // Avoid competing every frame with another persistent overlay.
                if(cover==lastCover && now<retryLayer) return;
                lastCover=cover;
                retryLayer=now+1;
            }
            restoreTop=false;
            Native.SetWindowPos(Handle,Native.HWND_TOPMOST,0,0,0,0,RaiseFlags|(show?Native.SWP_SHOWWINDOW:0));
        }

        void EnsureSurfaceDimensions(int width,int height)
        {
            if(frame!=null && frame.Width==width && frame.Height==height) return;
            if(frame!=null) { canvas.Dispose(); frame.Dispose(); sprite.Dispose(); }
            frame=new SKBitmap(width,height,SKColorType.Bgra8888,SKAlphaType.Premul);
            sprite=new SpriteSurface(width,height);
            canvas=new SKCanvas(frame);
            canvas.Clear(SKColors.Transparent);
        }

        void ResizeSurface(int index)
        {
            if(bongoMode) {
                sizeIndex=index;
                float scale=IsHandleCreated?SafeDpiScale():PetScales[index];
                // Render Bongo pet at exact 1:1 original Follow-mode scale (no extra zoom).
                float bs=scale;
                int w=8*(int)Math.Ceiling(BongoState.LogicalW*bs/8.0);
                int h=8*(int)Math.Ceiling(BongoState.LogicalH*bs/8.0);
                EnsureSurfaceDimensions(Math.Max(120,w),Math.Max(96,h));
                return;
            }
            int side=8*(int)Math.Ceiling(46*PetScales[index]/PetScales[1]);
            if(frame!=null && index==sizeIndex && frame.Width==side && frame.Height==side) return;
            // Scale the backing tile too, retaining the same space for
            // the ears, raised tail, stars and speech bubble at high DPI.
            sizeIndex=index;
            EnsureSurfaceDimensions(side,side);
        }

        void UpdateWindowInteractivity()
        {
            if(!IsHandleCreated) return;
            int ex=Native.GetWindowLong(Handle,Native.GWL_EXSTYLE);
            bool clickThrough=!bongoMode || !bongoDragUnlocked;
            if(clickThrough) ex|=Native.WS_EX_TRANSPARENT;
            else ex&=~Native.WS_EX_TRANSPARENT;
            Native.SetWindowLong(Handle,Native.GWL_EXSTYLE,ex);
        }

        void ClampBongoOffset(Rectangle workArea)
        {
            int defX=workArea.Right-frame.Width;
            int defY=workArea.Bottom-frame.Height;
            int wx=Math.Max(workArea.Left,Math.Min(workArea.Right-frame.Width,defX+bongoOffsetX));
            int wy=Math.Max(workArea.Top,Math.Min(workArea.Bottom-frame.Height,defY+bongoOffsetY));
            bongoOffsetX=wx-defX;
            bongoOffsetY=wy-defY;
        }

        void SaveBongoPos()
        {
            SaveText(BongoPosFile,string.Format(CultureInfo.InvariantCulture,"{0},{1}",bongoOffsetX,bongoOffsetY));
        }

        void LoadBongoPos()
        {
            hasCustomBongoPos=false;
            bongoOffsetX=bongoOffsetY=0;
            try {
                if(!File.Exists(BongoPosFile)) return;
                string[] parts=File.ReadAllText(BongoPosFile).Trim().Split(',');
                int ox,oy;
                if(parts.Length==2 && int.TryParse(parts[0],out ox) && int.TryParse(parts[1],out oy)) {
                    bongoOffsetX=ox;
                    bongoOffsetY=oy;
                    hasCustomBongoPos=true;
                }
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
        }

        void SaveBongoCount()
        {
            bongoCountDirty=false;
            SaveText(BongoCountFile,bongo.TapCount.ToString(CultureInfo.InvariantCulture));
        }

        void LoadBongoCount()
        {
            try {
                long c;
                if(File.Exists(BongoCountFile) && long.TryParse(File.ReadAllText(BongoCountFile).Trim(),out c) && c>=0)
                    bongo.TapCount=c;
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
        }

        static int ReadBongoSound(string path)
        {
            try {
                int v;
                if(File.Exists(path) && int.TryParse(File.ReadAllText(path).Trim(),out v) && v>=0 && v<=2)
                    return v;
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
            return SoundEngine.BongoSoundMech;
        }

        static string BongoSoundLabel(int style)
        {
            if(style==SoundEngine.BongoSoundSlap) return "拍桌";
            if(style==SoundEngine.BongoSoundMute) return "静音";
            return "机械轴";
        }

        void SetBongoMode(bool on,bool persist)
        {
            if(bongoMode==on && !persist) return;
            bongoMode=on;
            bongoDragging=false;
            bongo.ClearHeld();
            if(persist) SaveText(ModeFile,bongoMode?"bongo":"follow");
            if(bongoMode) {
                pointerRestoreRetries=0;
                yarn.Suspend();
                sound.SetPurr(false);
                if(controlProbe!=null) controlProbe.Clear();
                motion.SetWindowEdge(new WindowEdgeInfo());
                motion.Reset();
                CursorHider.SetPressed(false);
                CursorHider.Show();
                ResizeSurface(sizeIndex);
                UpdateWindowInteractivity();
            } else {
                if(bongoCountDirty) SaveBongoCount();
                bongoDragUnlocked=false;
                UpdateWindowInteractivity();
                ResizeSurface(sizeIndex);
                motion.Reset();
                if(persist && !paused && !locked && pointerMenu!=null && pointerMenu.Checked) EnablePointer();
            }
            if(modeFollowItem!=null) modeFollowItem.Checked=!bongoMode;
            if(modeBongoItem!=null) modeBongoItem.Checked=bongoMode;
            if(bongoDragItem!=null) bongoDragItem.Checked=bongoDragUnlocked;
            RefreshTrayLabels();
            restoreTop=wake=true;
        }

        static int SavedSize(string path)
        {
            try {
                int index;
                if(File.Exists(path) && int.TryParse(File.ReadAllText(path),out index) &&
                    index>=0 && index<PetScales.Length) return index;
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
            return 1;
        }

        void EnsureMenuFonts()
        {
            if(menuFont!=null) return;
            try {
                menuFont=new Font("Microsoft YaHei UI",9f,FontStyle.Regular);
                menuBoldFont=new Font("Microsoft YaHei UI",9.25f,FontStyle.Bold);
            } catch {
                menuFont=new Font(SystemFonts.MenuFont.FontFamily,9f,FontStyle.Regular);
                menuBoldFont=new Font(SystemFonts.MenuFont.FontFamily,9.25f,FontStyle.Bold);
            }
        }

        static ToolStripMenuItem StyleMenuItem(ToolStripMenuItem item,int rightPad=14)
        {
            item.Padding=new Padding(2,4,rightPad,4);
            item.ImageScaling=ToolStripItemImageScaling.None;
            return item;
        }

        void StyleDropDown(ToolStripDropDown dd)
        {
            EnsureMenuFonts();
            dd.Renderer=menuRenderer;
            dd.Font=menuFont;
            dd.ImageScalingSize=new Size(18,18);
            dd.Padding=new Padding(0,4,0,4);
            var ddm=dd as ToolStripDropDownMenu;
            if(ddm!=null) ddm.ShowImageMargin=true;
        }

        static string ShortPersonalityName(string name)
        {
            return string.IsNullOrEmpty(name)?"":name.Replace("（默认）","");
        }

        string ActiveMoodLabel()
        {
            for(int i=0;i<Motion.MoodPresets.Length;i++)
                if(motion.MoodMode==Motion.MoodPresets[i].Value) return Motion.MoodPresets[i].Name;
            return "自定义";
        }

        static string FormatTrayTooltip(string breedName,string personalityName,bool isPaused,bool isBongo=false)
        {
            string state=isPaused?"已暂停":(isBongo?"Bongo 键鼠同步":ShortPersonalityName(personalityName));
            string tip=breedName+" · "+state+"（双击退出）";
            return tip.Length>63?tip.Substring(0,63):tip;
        }

        ToolStripMenuItem SizeMenu(string path)
        {
            var size=StyleMenuItem(new ToolStripMenuItem("体型"));
            StyleDropDown(size.DropDown);
            for(int i=0;i<SizeLabels.Length;i++) {
                int index=i;
                var item=StyleMenuItem(new ToolStripMenuItem(SizeLabels[i]) { Checked=i==sizeIndex });
                item.Click+=delegate {
                    if(index==sizeIndex) return;
                    Wake();
                    ResizeSurface(index);
                    foreach(ToolStripMenuItem choice in size.DropDownItems) choice.Checked=choice==item;
                    RefreshTrayLabels();
                    if(!string.IsNullOrEmpty(path)) SaveText(path,index.ToString(CultureInfo.InvariantCulture));
                };
                size.DropDownItems.Add(item);
            }
            return size;
        }

        static void SaveText(string path,string content)
        {
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path,content);
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
        }

        static string SavedCoat(string path)
        {
            try {
                if(File.Exists(path)) return BreedSpec.ValidKey(File.ReadAllText(path));
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
            return BreedSpec.All[0].Key;
        }

        void RefreshBreedChecks()
        {
            if(breedMenu==null) return;
            for(int i=0;i<BreedSpec.All.Length && i<breedMenu.DropDownItems.Count;i++) {
                var mi=breedMenu.DropDownItems[i] as ToolStripMenuItem;
                if(mi!=null) mi.Checked=motion.BreedKey==BreedSpec.All[i].Key;
            }
        }

        void RefreshSizeChecks()
        {
            if(sizeMenu==null) return;
            for(int i=0;i<SizeLabels.Length && i<sizeMenu.DropDownItems.Count;i++) {
                var mi=sizeMenu.DropDownItems[i] as ToolStripMenuItem;
                if(mi!=null) mi.Checked=sizeIndex==i;
            }
        }

        void RefreshTrayLabels()
        {
            if(statusHeaderMenu!=null) {
                string statusText=paused?"已暂停":(bongoMode?"Bongo 键鼠同步":(motion.CanPet?"陪伴中(可撸)":"陪伴中(高冷)"));
                statusHeaderMenu.Text=motion.Breed.Name+"  ·  "+statusText;
                statusHeaderMenu.Image=breedIcons.Get(motion.BreedKey,18);
            }
            if(pauseMenu!=null) pauseMenu.Text=(paused?"恢复":"暂停")+(motion.Breed.Kind==AnimalKind.Cat?"猫咪":motion.Breed.Name);
            if(meowMenu!=null) { meowMenu.Enabled=!paused; meowMenu.Text=motion.CallLabel; }
            if(petActions!=null) {
                petActions.Visible=!bongoMode && motion.Breed.Kind!=AnimalKind.Cat;
                petActions.Enabled=!paused && !bongoMode;
                petActions.DropDownItems[2].Visible=motion.Breed.Kind!=AnimalKind.Hamster;
                petActions.DropDownItems[0].Text=motion.SignatureLabel;
            }
            if(modeMenu!=null) modeMenu.Text="陪伴模式  ·  "+(bongoMode?"右下角 Bongo":"跟随互动");
            if(modeFollowItem!=null) modeFollowItem.Checked=!bongoMode;
            if(modeBongoItem!=null) modeBongoItem.Checked=bongoMode;
            if(bongoCounterItem!=null) bongoCounterItem.Checked=bongoCounter;
            if(bongoMirrorItem!=null) bongoMirrorItem.Checked=bongoMirror;
            if(bongoDragItem!=null) bongoDragItem.Checked=bongoDragUnlocked;
            if(bongoSoundMenu!=null) {
                bongoSoundMenu.Text="Bongo 敲击音效  ·  "+BongoSoundLabel(bongoSoundStyle);
                for(int i=0;i<bongoSoundMenu.DropDownItems.Count;i++) {
                    var mi=bongoSoundMenu.DropDownItems[i] as ToolStripMenuItem;
                    if(mi!=null) mi.Checked=((int)mi.Tag==bongoSoundStyle);
                }
            }
            if(breedMenu!=null) breedMenu.Text="品种  ·  "+motion.Breed.Name;
            if(sizeMenu!=null) sizeMenu.Text="体型  ·  "+SizeLabels[sizeIndex];
            if(moodMenu!=null) moodMenu.Text="心情  ·  "+ActiveMoodLabel();
            if(interactMenu!=null) {
                int onCount=(tugEnabled?1:0)+(perchEnabled?1:0)+(iconsEnabled?1:0)+(controlsEnabled?1:0)+(musicEnabled?1:0)+(motion.AllowPlay?1:0);
                interactMenu.Text="互动玩法  ·  "+onCount+"/6";
            }
            UpdateTrayTitle();
        }

        void UpdateTrayTitle()
        {
            string name=motion.Breed.Name;
            Text=name+(bongoMode?" · Bongo 陪伴":" · 原生交互版");
            if(tray!=null) tray.Text=FormatTrayTooltip(name,motion.PersonalityName,paused,bongoMode);
        }

        ToolStripMenuItem BreedMenu(string path)
        {
            var menu=StyleMenuItem(new ToolStripMenuItem("品种"),26);
            StyleDropDown(menu.DropDown);
            for(int i=0;i<BreedSpec.All.Length;i++) {
                BreedSpec b=BreedSpec.All[i];
                PersonalityProfile prof=Motion.FindPersonality(b.DefaultPersonality);
                string traitName=ShortPersonalityName(prof.Name);
                if(b.Kind!=AnimalKind.Cat && traitName.EndsWith("猫",StringComparison.Ordinal))
                    traitName=traitName.Substring(0,traitName.Length-1)+(b.Kind==AnimalKind.Dog?"狗":b.Kind==AnimalKind.Hamster?"鼠":"兔");
                string trait=traitName+" · "+(prof.Pettable?"可撸":"躲手");
                var item=StyleMenuItem(new ToolStripMenuItem(b.Name+"  ·  "+trait) {
                    Checked=motion.BreedKey==b.Key,
                    Image=breedIcons.Get(b.Key,18),
                    ToolTipText=prof.Summary
                },44);
                item.Click+=delegate {
                    if(motion.BreedKey==b.Key) return;
                    Wake();
                    if(tray!=null && !bongoMode) motion.BeginBreedHandoff(b.Key,Screen.FromPoint(Cursor.Position).WorkingArea,timer.Elapsed.TotalSeconds);
                    else motion.SetBreed(b.Key);
                    foreach(ToolStripItem entry in menu.DropDownItems) {
                        var mi=entry as ToolStripMenuItem;
                        if(mi!=null) mi.Checked=mi==item;
                    }
                    CursorHider.SetCoat(b.Key);
                    yarn.SetCoat(b.Key);
                    RefreshTrayLabels();
                    if(!string.IsNullOrEmpty(path)) SaveText(path,b.Key);
                };
                menu.DropDownItems.Add(item);
            }
            return menu;
        }

        static string SavedMood(string path)
        {
            try {
                if(File.Exists(path)) return Motion.ValidMood(File.ReadAllText(path));
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
            return "auto";
        }

        void RefreshMoodChecks(ToolStripMenuItem menu)
        {
            bool presetMatched=false;
            for(int i=0;i<Motion.MoodPresets.Length;i++) {
                var item=menu.DropDownItems[i] as ToolStripMenuItem;
                if(item==null) continue;
                bool matched=motion.MoodMode==Motion.MoodPresets[i].Value;
                item.Checked=matched;
                if(matched) presetMatched=true;
            }
            var custom=menu.DropDownItems[menu.DropDownItems.Count-1] as ToolStripMenuItem;
            if(custom!=null) custom.Checked=!presetMatched;
        }

        void EditMood(string path,ToolStripMenuItem targetMoodMenu)
        {
            Wake();
            moodDialogOpen=true;
            try {
                EnsureMenuFonts();
                int[] values=motion.CurrentMoodValues();
                string[] names={"精力","好奇心","兴奋度","亲密度","困意"};
                using(var dialog=new Form()) {
                    dialog.Text="猫咪心情 · 自定义";
                    dialog.Font=menuFont;
                    dialog.StartPosition=FormStartPosition.CenterScreen;
                    dialog.AutoScaleDimensions=new SizeF(96,96);
                    dialog.AutoScaleMode=AutoScaleMode.Dpi;
                    dialog.ClientSize=new Size(382,336);
                    dialog.BackColor=Color.FromArgb(251,249,244);
                    dialog.MaximizeBox=dialog.MinimizeBox=false;
                    dialog.FormBorderStyle=FormBorderStyle.FixedDialog;
                    dialog.TopMost=true;

                    var header=new Label {
                        Left=18, Top=14, AutoSize=true,
                        Text=motion.Breed.Name+" · "+ShortPersonalityName(motion.PersonalityName)+"（"+(motion.CanPet?"可撸":"躲手")+"）"
                    };
                    dialog.Controls.Add(header);

                    var bars=new TrackBar[5];
                    var labels=new Label[5];
                    for(int i=0;i<names.Length;i++) {
                        int index=i, y=46+46*i;
                        var number=new Label { Left=330, Top=y+2, AutoSize=true, Text=values[i].ToString(CultureInfo.InvariantCulture) };
                        var bar=new TrackBar {
                            Left=82, Top=y-4, Width=240, Maximum=100,
                            TickFrequency=10, Value=values[i], AccessibleName=names[i]
                        };
                        bar.ValueChanged+=delegate {
                            values[index]=bar.Value;
                            number.Text=bar.Value.ToString(CultureInfo.InvariantCulture);
                        };
                        bars[i]=bar;
                        labels[i]=number;
                        dialog.Controls.Add(new Label { Left=18, Top=y+2, AutoSize=true, Text=names[i] });
                        dialog.Controls.Add(bar);
                        dialog.Controls.Add(number);
                    }

                    var reset=new Button { Left=18, Top=286, Width=118, Height=30, Text="恢复性格基线" };
                    reset.Click+=delegate {
                        PersonalityProfile prof=Motion.FindPersonality(motion.PersonalityKey);
                        for(int i=0;i<5;i++) {
                            bars[i].Value=prof.Base[i];
                            values[i]=prof.Base[i];
                            labels[i].Text=prof.Base[i].ToString(CultureInfo.InvariantCulture);
                        }
                    };
                    var save=new Button { Left=180, Top=286, Width=86, Height=30, Text="应用", DialogResult=DialogResult.OK };
                    var cancel=new Button { Left=276, Top=286, Width=86, Height=30, Text="取消", DialogResult=DialogResult.Cancel };
                    dialog.Controls.Add(reset);
                    dialog.Controls.Add(save);
                    dialog.Controls.Add(cancel);
                    dialog.AcceptButton=save;
                    dialog.CancelButton=cancel;

                    if(dialog.ShowDialog()==DialogResult.OK) {
                        string custom=string.Format(CultureInfo.InvariantCulture,"{0},{1},{2},{3},{4}",
                            values[0],values[1],values[2],values[3],values[4]);
                        motion.SetMood(custom);
                        RefreshMoodChecks(targetMoodMenu);
                        RefreshTrayLabels();
                        if(!string.IsNullOrEmpty(path)) SaveText(path,custom);
                        Wake();
                    }
                }
            } finally {
                moodDialogOpen=false;
                restoreTop=true;
            }
        }

        ToolStripMenuItem MoodMenu(string path)
        {
            var menu=StyleMenuItem(new ToolStripMenuItem("心情"));
            StyleDropDown(menu.DropDown);
            for(int i=0;i<Motion.MoodPresets.Length;i++) {
                MoodPreset preset=Motion.MoodPresets[i];
                var item=StyleMenuItem(new ToolStripMenuItem(preset.Name) { Checked=motion.MoodMode==preset.Value });
                item.Click+=delegate {
                    if(motion.MoodMode==preset.Value) return;
                    Wake();
                    motion.SetMood(preset.Value);
                    RefreshMoodChecks(menu);
                    RefreshTrayLabels();
                    if(!string.IsNullOrEmpty(path)) SaveText(path,preset.Value);
                };
                menu.DropDownItems.Add(item);
            }
            menu.DropDownItems.Add(new ToolStripSeparator());
            var custom=StyleMenuItem(new ToolStripMenuItem("自定义…"));
            custom.Click+=delegate { EditMood(path,menu); };
            menu.DropDownItems.Add(custom);
            RefreshMoodChecks(menu);
            return menu;
        }

        static bool ReadFlag(string path,bool fallback)
        {
            try {
                if(!File.Exists(path)) return fallback;
                string raw=File.ReadAllText(path).Trim();
                return raw=="1" || (raw!="0" && fallback);
            } catch(IOException) { return fallback; }
            catch(UnauthorizedAccessException) { return fallback; }
        }

        static bool IsAutoStartEnabled()
        {
            try {
                using(var key=Registry.CurrentUser.OpenSubKey(AutoStartKey,false)) {
                    if(key==null) return false;
                    object val=key.GetValue(AutoStartValue);
                    return val!=null && val.ToString().Length>0;
                }
            } catch(SecurityException) { return false; }
            catch(UnauthorizedAccessException) { return false; }
            catch(IOException) { return false; }
        }

        static bool SetAutoStart(bool on,string exePath)
        {
            try {
                using(var key=Registry.CurrentUser.CreateSubKey(AutoStartKey)) {
                    if(key==null) return false;
                    if(on) key.SetValue(AutoStartValue,"\""+exePath+"\"");
                    else key.DeleteValue(AutoStartValue,false);
                    return true;
                }
            } catch(SecurityException) { return false; }
            catch(UnauthorizedAccessException) { return false; }
            catch(IOException) { return false; }
        }

        void SetPaused(bool next,bool persist)
        {
            if(paused==next && !persist) return;
            paused=next;
            if(persist) SaveText(PausedFile,paused?"1":"0");
            RefreshTrayLabels();
            if(paused) {
                yarn.Suspend();
                sound.SetPurr(false);
                bongo.ClearHeld();
                if(bongoCountDirty) SaveBongoCount();
                if(controlProbe!=null) controlProbe.Clear();
                if(audioProbe!=null) audioProbe.Enabled=false;
                motion.SetWindowEdge(new WindowEdgeInfo());
                motion.SetAudioPeak(0f);
                CursorHider.SetPressed(false);
                CursorHider.Show();
                motion.Reset();
                if(IsHandleCreated) Native.ShowWindow(Handle,Native.SW_HIDE);
            } else {
                motion.Reset();
                if(!locked && !bongoMode && pointerMenu!=null && pointerMenu.Checked && persist) EnablePointer();
                displayChanged=restoreTop=wake=true;
            }
        }

        static bool PointerEnabled()
        {
            return ReadFlag(PointerFile,true);
        }

        void EnablePointer()
        {
            CursorHider.SetCoat(motion.BreedKey);
            if(CursorHider.UseCatTheme()) return;
            if(pointerMenu!=null) pointerMenu.Checked=false;
            if(tray!=null) tray.ShowBalloonTip(3500,motion.Breed.Name,"无法应用猫咪指针，请从托盘重试。",ToolTipIcon.Warning);
        }

        void OpenConfigFolder()
        {
            try {
                string dir=Path.GetDirectoryName(SizeFile);
                Directory.CreateDirectory(dir);
                Process.Start("explorer.exe",dir);
            } catch {
                if(tray!=null) tray.ShowBalloonTip(3500,motion.Breed.Name,"无法打开配置文件夹。",ToolTipIcon.Warning);
            }
        }

        void ApplyDefaultSettings(bool liveSystem)
        {
            bongoMode=false;
            bongoCounter=true;
            bongoSoundStyle=SoundEngine.BongoSoundMech;
            bongoMirror=false;
            bongoDragUnlocked=false;
            hasCustomBongoPos=false;
            bongoOffsetX=bongoOffsetY=0;
            bongo.ClearHeld();
            UpdateWindowInteractivity();
            ResizeSurface(1);
            motion.SetBreed("black");
            motion.SetMood("auto");
            sound.Enabled=true;
            tugEnabled=true;
            perchEnabled=true;
            iconsEnabled=true;
            controlsEnabled=true;
            musicEnabled=true;
            motion.AllowPlay=false;
            if(breedMenu!=null) RefreshBreedChecks();
            if(sizeMenu!=null) RefreshSizeChecks();
            if(moodMenu!=null) RefreshMoodChecks(moodMenu);
            if(soundMenu!=null) soundMenu.Checked=true;
            if(pointerMenu!=null) pointerMenu.Checked=true;
            if(tugMenu!=null) tugMenu.Checked=true;
            if(perchMenu!=null) perchMenu.Checked=true;
            if(iconsMenu!=null) iconsMenu.Checked=true;
            if(controlsMenu!=null) controlsMenu.Checked=true;
            if(musicMenu!=null) musicMenu.Checked=true;
            if(play!=null) play.Checked=false;
            if(audioProbe!=null) audioProbe.Enabled=!paused && !locked;
            CursorHider.SetCoat("black");
            yarn.SetCoat("black");
            if(paused) SetPaused(false,liveSystem);
            else if(liveSystem && !locked) EnablePointer();
            if(liveSystem) {
                SaveText(SizeFile,"1");
                SaveText(CoatFile,"black");
                SaveText(MoodFile,"auto");
                SaveText(PointerFile,"1");
                SaveText(SoundFile,"1");
                SaveText(TugFile,"1");
                SaveText(PerchFile,"1");
                SaveText(IconsFile,"1");
                SaveText(ControlsFile,"1");
                SaveText(MusicFile,"1");
                SaveText(PausedFile,"0");
                SaveText(ModeFile,"follow");
                SaveText(BongoCounterFile,"1");
                SaveText(BongoSoundFile,"1");
                SaveText(BongoMirrorFile,"0");
                try { if(File.Exists(BongoPosFile)) File.Delete(BongoPosFile); } catch(IOException) {} catch(UnauthorizedAccessException) {}
            }
            RefreshTrayLabels();
            Wake();
        }

        void ConfirmResetSettings()
        {
            Wake();
            moodDialogOpen=true;
            try {
                var res=MessageBox.Show(
                    "确定要恢复猫咪默认设置吗？\n\n将重置为：黑猫（酷黑猎手）、中号体型、自动心情，开启猫咪指针、音效与常规互动（不会修改开机自启）。",
                    "恢复默认设置",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2,
                    MessageBoxOptions.ServiceNotification);
                if(res==DialogResult.Yes) ApplyDefaultSettings(true);
            } finally {
                moodDialogOpen=false;
                restoreTop=true;
            }
        }

        ContextMenuStrip BuildTrayMenu(string coatPath,string sizePath,string moodPath,bool liveSystem)
        {
            EnsureMenuFonts();
            var menu=new ContextMenuStrip();
            StyleDropDown(menu);
            menu.Opening+=delegate {
                menuRenderer.RefreshTheme();
                RefreshTrayLabels();
                Wake();
            };

            // 1. Live pet status header card
            statusHeaderMenu=StyleMenuItem(new ToolStripMenuItem {
                Enabled=false,
                Tag="header",
                Font=menuBoldFont
            });
            statusHeaderMenu.Padding=new Padding(2,6,34,6);
            menu.Items.Add(statusHeaderMenu);
            menu.Items.Add(new ToolStripSeparator());

            // 2. Quick actions
            meowMenu=StyleMenuItem(new ToolStripMenuItem("喵一声") { Enabled=!paused });
            meowMenu.Click+=delegate {
                if(paused || locked) return;
                Wake();
                if(bongoMode) bongoMotion.TriggerMeow(timer.Elapsed.TotalSeconds);
                else motion.TriggerMeow(timer.Elapsed.TotalSeconds);
            };
            menu.Items.Add(meowMenu);
            petActions=StyleMenuItem(new ToolStripMenuItem("动物动作"));
            string[] commands={"purr360","stretch","wash","yawn","tilt","loaf","knead","hunt","pounce","chase","belly","dream"};
            string[] names={motion.SignatureLabel,"伸懒腰","洗脸","打哈欠","歪头","揣手趴","交替踩爪","伏地观察","蓄力扑跳","追逐转圈","露肚皮","打盹"};
            for(int i=0;i<commands.Length;i++) {
                string command=commands[i];
                var action=StyleMenuItem(new ToolStripMenuItem(names[i]));
                action.Click+=delegate {
                    if(paused || locked) return;
                    Wake();
                    queuedAnimalAction=command;
                };
                petActions.DropDownItems.Add(action);
            }
            menu.Items.Add(petActions);

            pauseMenu=StyleMenuItem(new ToolStripMenuItem(paused?"恢复猫咪":"暂停猫咪"));
            pauseMenu.Click+=delegate { SetPaused(!paused,liveSystem); };
            menu.Items.Add(pauseMenu);
            menu.Items.Add(new ToolStripSeparator());

            // 3. Mode, appearance & state submenus (with right-aligned live value summary)
            modeMenu=StyleMenuItem(new ToolStripMenuItem("陪伴模式"));
            StyleDropDown(modeMenu.DropDown);
            modeFollowItem=StyleMenuItem(new ToolStripMenuItem("跟随鼠标互动") { Checked=!bongoMode });
            modeFollowItem.Click+=delegate { SetBongoMode(false,liveSystem); };
            modeBongoItem=StyleMenuItem(new ToolStripMenuItem("右下角 Bongo 陪伴（键鼠同步）") { Checked=bongoMode });
            modeBongoItem.Click+=delegate { SetBongoMode(true,liveSystem); };
            modeMenu.DropDownItems.Add(modeFollowItem);
            modeMenu.DropDownItems.Add(modeBongoItem);
            modeMenu.DropDownItems.Add(new ToolStripSeparator());
            bongoCounterItem=StyleMenuItem(new ToolStripMenuItem("Bongo 计数牌") { Checked=bongoCounter,CheckOnClick=true });
            bongoCounterItem.Click+=delegate {
                bongoCounter=bongoCounterItem.Checked;
                if(liveSystem) SaveText(BongoCounterFile,bongoCounter?"1":"0");
                wake=true;
            };
            modeMenu.DropDownItems.Add(bongoCounterItem);
            bongoSoundMenu=StyleMenuItem(new ToolStripMenuItem("Bongo 敲击音效"));
            StyleDropDown(bongoSoundMenu.DropDown);
            int[] sStyles={SoundEngine.BongoSoundMech,SoundEngine.BongoSoundSlap,SoundEngine.BongoSoundMute};
            string[] sNames={"机械轴","拍桌","静音"};
            for(int i=0;i<sStyles.Length;i++) {
                int st=sStyles[i];
                var si=StyleMenuItem(new ToolStripMenuItem(sNames[i]) { Tag=st,Checked=bongoSoundStyle==st });
                si.Click+=delegate {
                    bongoSoundStyle=st;
                    if(liveSystem) SaveText(BongoSoundFile,st.ToString(CultureInfo.InvariantCulture));
                    RefreshTrayLabels();
                    if(st!=SoundEngine.BongoSoundMute && sound.Enabled) sound.PlayBongoKey(st);
                };
                bongoSoundMenu.DropDownItems.Add(si);
            }
            modeMenu.DropDownItems.Add(bongoSoundMenu);
            bongoMirrorItem=StyleMenuItem(new ToolStripMenuItem("Bongo 左右镜像") { Checked=bongoMirror,CheckOnClick=true });
            bongoMirrorItem.Click+=delegate {
                bongoMirror=bongoMirrorItem.Checked;
                if(liveSystem) SaveText(BongoMirrorFile,bongoMirror?"1":"0");
                wake=true;
            };
            modeMenu.DropDownItems.Add(bongoMirrorItem);
            bongoDragItem=StyleMenuItem(new ToolStripMenuItem("Bongo 自由拖动位置") { Checked=bongoDragUnlocked,CheckOnClick=true });
            bongoDragItem.Click+=delegate {
                bongoDragUnlocked=bongoDragItem.Checked;
                bongoDragging=false;
                UpdateWindowInteractivity();
                wake=true;
            };
            modeMenu.DropDownItems.Add(bongoDragItem);
            var bongoResetPos=StyleMenuItem(new ToolStripMenuItem("重置到右下角"));
            bongoResetPos.Click+=delegate {
                hasCustomBongoPos=false;
                bongoOffsetX=bongoOffsetY=0;
                if(liveSystem) {
                    try { if(File.Exists(BongoPosFile)) File.Delete(BongoPosFile); } catch(IOException) {} catch(UnauthorizedAccessException) {}
                }
                wake=true;
            };
            modeMenu.DropDownItems.Add(bongoResetPos);
            var bongoResetCnt=StyleMenuItem(new ToolStripMenuItem("重置计数"));
            bongoResetCnt.Click+=delegate {
                bongo.ResetCounter();
                if(liveSystem) SaveBongoCount();
                wake=true;
            };
            modeMenu.DropDownItems.Add(bongoResetCnt);
            menu.Items.Add(modeMenu);

            breedMenu=BreedMenu(coatPath);
            menu.Items.Add(breedMenu);
            sizeMenu=SizeMenu(sizePath);
            menu.Items.Add(sizeMenu);
            moodMenu=MoodMenu(moodPath);
            menu.Items.Add(moodMenu);
            menu.Items.Add(new ToolStripSeparator());

            // 4. Grouped interactions submenu + top-level 1-click toggles
            interactMenu=StyleMenuItem(new ToolStripMenuItem("互动玩法"));
            StyleDropDown(interactMenu.DropDown);

            tugMenu=StyleMenuItem(new ToolStripMenuItem("窗口边框拔河") { Checked=tugEnabled,CheckOnClick=true });
            tugMenu.Click+=delegate {
                tugEnabled=tugMenu.Checked;
                if(!tugEnabled && motion.EdgeHolding) {
                    CursorHider.SetPressed(false);
                    motion.Release(Cursor.Position,timer.Elapsed.TotalSeconds);
                }
                RefreshTrayLabels();
                if(liveSystem) SaveText(TugFile,tugEnabled?"1":"0");
            };
            interactMenu.DropDownItems.Add(tugMenu);

            perchMenu=StyleMenuItem(new ToolStripMenuItem("趴窗口上沿陪写") { Checked=perchEnabled,CheckOnClick=true });
            perchMenu.Click+=delegate {
                perchEnabled=perchMenu.Checked;
                if(!perchEnabled) motion.SetWindowEdge(new WindowEdgeInfo());
                RefreshTrayLabels();
                if(liveSystem) SaveText(PerchFile,perchEnabled?"1":"0");
            };
            interactMenu.DropDownItems.Add(perchMenu);

            iconsMenu=StyleMenuItem(new ToolStripMenuItem("桌面图标打包搬运") { Checked=iconsEnabled,CheckOnClick=true });
            iconsMenu.Click+=delegate {
                iconsEnabled=iconsMenu.Checked;
                if(!iconsEnabled && (motion.IconHolding || motion.IconDragging))
                    motion.Release(Cursor.Position,timer.Elapsed.TotalSeconds);
                RefreshTrayLabels();
                if(liveSystem) SaveText(IconsFile,iconsEnabled?"1":"0");
            };
            interactMenu.DropDownItems.Add(iconsMenu);

            controlsMenu=StyleMenuItem(new ToolStripMenuItem("控件互动（输入/按钮/链接/滑块）") { Checked=controlsEnabled,CheckOnClick=true });
            controlsMenu.Click+=delegate {
                controlsEnabled=controlsMenu.Checked;
                if(!controlsEnabled) {
                    if(controlProbe!=null) controlProbe.Clear();
                    motion.SetControlHover(new ControlHitInfo(),false,false);
                }
                RefreshTrayLabels();
                if(liveSystem) SaveText(ControlsFile,controlsEnabled?"1":"0");
            };
            interactMenu.DropDownItems.Add(controlsMenu);

            musicMenu=StyleMenuItem(new ToolStripMenuItem("听歌踩点律动") { Checked=musicEnabled,CheckOnClick=true });
            musicMenu.Click+=delegate {
                musicEnabled=musicMenu.Checked;
                if(audioProbe!=null) audioProbe.Enabled=musicEnabled && !paused && !locked;
                if(!musicEnabled) motion.SetAudioPeak(0f);
                RefreshTrayLabels();
                if(liveSystem) SaveText(MusicFile,musicEnabled?"1":"0");
            };
            interactMenu.DropDownItems.Add(musicMenu);

            interactMenu.DropDownItems.Add(new ToolStripSeparator());

            play=StyleMenuItem(new ToolStripMenuItem("闲置拨毛线球（会移动指针）") { Checked=motion.AllowPlay,CheckOnClick=true });
            play.CheckedChanged+=delegate {
                motion.AllowPlay=play.Checked;
                RefreshTrayLabels();
                Wake();
            };
            interactMenu.DropDownItems.Add(play);
            menu.Items.Add(interactMenu);

            pointerMenu=StyleMenuItem(new ToolStripMenuItem("猫咪指针") { Checked=liveSystem?PointerEnabled():true,CheckOnClick=true });
            pointerMenu.Click+=delegate {
                if(!liveSystem) return;
                if(!paused) {
                    if(pointerMenu.Checked) EnablePointer();
                    else if(CursorHider.IsHidden && !CursorHider.Show()) {
                        pointerMenu.Checked=true;
                        if(tray!=null) tray.ShowBalloonTip(3500,motion.Breed.Name,"无法恢复系统指针，请重试。",ToolTipIcon.Warning);
                        return;
                    }
                }
                SaveText(PointerFile,pointerMenu.Checked?"1":"0");
            };
            menu.Items.Add(pointerMenu);

            soundMenu=StyleMenuItem(new ToolStripMenuItem("音效") { Checked=sound.Enabled,CheckOnClick=true });
            soundMenu.Click+=delegate {
                sound.Enabled=soundMenu.Checked;
                if(liveSystem) SaveText(SoundFile,soundMenu.Checked?"1":"0");
            };
            menu.Items.Add(soundMenu);
            menu.Items.Add(new ToolStripSeparator());

            // 5. System settings & exit
            var systemMenu=StyleMenuItem(new ToolStripMenuItem("系统设置"));
            StyleDropDown(systemMenu.DropDown);

            autoStartMenu=StyleMenuItem(new ToolStripMenuItem("开机自启") { Checked=liveSystem && IsAutoStartEnabled(),CheckOnClick=true });
            autoStartMenu.Click+=delegate {
                if(!liveSystem) return;
                if(!SetAutoStart(autoStartMenu.Checked,Application.ExecutablePath)) {
                    autoStartMenu.Checked=IsAutoStartEnabled();
                    if(tray!=null) tray.ShowBalloonTip(3500,motion.Breed.Name,"无法更新开机自启设置。",ToolTipIcon.Warning);
                }
            };
            systemMenu.DropDownItems.Add(autoStartMenu);

            var openDirMenu=StyleMenuItem(new ToolStripMenuItem("打开配置文件夹"));
            openDirMenu.Click+=delegate { if(liveSystem) OpenConfigFolder(); };
            systemMenu.DropDownItems.Add(openDirMenu);

            systemMenu.DropDownItems.Add(new ToolStripSeparator());

            var resetMenu=StyleMenuItem(new ToolStripMenuItem("恢复默认设置…"));
            resetMenu.Click+=delegate { if(liveSystem) ConfirmResetSettings(); };
            systemMenu.DropDownItems.Add(resetMenu);
            menu.Items.Add(systemMenu);

            var exitMenu=StyleMenuItem(new ToolStripMenuItem("退出"));
            exitMenu.Click+=delegate { exit=true; };
            menu.Items.Add(exitMenu);

            RefreshTrayLabels();
            return menu;
        }

        void SetupTray()
        {
            bongoMode=File.Exists(ModeFile) && File.ReadAllText(ModeFile).Trim()=="bongo";
            bongoCounter=ReadFlag(BongoCounterFile,true);
            bongoSoundStyle=ReadBongoSound(BongoSoundFile);
            bongoMirror=ReadFlag(BongoMirrorFile,false);
            LoadBongoPos();
            LoadBongoCount();
            ResizeSurface(SavedSize(SizeFile));
            string savedCoat=SavedCoat(CoatFile);
            motion.SetBreed(savedCoat);
            motion.SetMood(SavedMood(MoodFile));
            CursorHider.SetCoat(savedCoat);
            yarn.SetCoat(savedCoat);
            sound.Enabled=ReadFlag(SoundFile,true);
            tugEnabled=ReadFlag(TugFile,true);
            perchEnabled=ReadFlag(PerchFile,true);
            iconsEnabled=ReadFlag(IconsFile,true);
            controlsEnabled=ReadFlag(ControlsFile,true);
            musicEnabled=ReadFlag(MusicFile,true);
            paused=ReadFlag(PausedFile,false);
            var menu=BuildTrayMenu(CoatFile,SizeFile,MoodFile,true);
            tray=new NotifyIcon { Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath),
                ContextMenuStrip=menu,Visible=true };
            UpdateTrayTitle();
            tray.DoubleClick+=delegate { exit=true; };
        }

        void PaintFrame(float scale,Rectangle? monitor=null)
        {
            canvas.Clear(SKColors.Transparent);
            // Layered windows use integral positions. Preserve the fractional
            // part in the drawing so a slow step can cross pixels smoothly.
            float x=Side/2+(float)(motion.X-Math.Round(motion.X));
            float y=Side/2+(float)(motion.Y-Math.Round(motion.Y));
            canvas.Save();
            if(monitor.HasValue && (motion.Meow>0 || motion.LifeFx.Z>0 || motion.ExtraBubble>0 || motion.AlertFx>0 || motion.HappyFx>0 || motion.SweatFx>0 || motion.ParcelFx>0 || motion.LinkQuestionFx>0 || motion.TypingEnergy>.05f || motion.MusicEnergy>.05f || motion.MusicStage>.02f || motion.HandoffActive)) {
                Rectangle area=monitor.Value;
                float left=(float)(area.Left-motion.X)+x,top=(float)(area.Top-motion.Y)+y;
                canvas.ClipRect(new SKRect(left,top,left+area.Width,top+area.Height));
            }
            render.Draw(canvas,motion,x,y,scale);
            canvas.Restore();
            canvas.Flush();
        }

        void OnDisplayChanged(object sender,EventArgs e)
        {
            displayChanged=restoreTop=wake=true;
        }

        void RunPet()
        {
            SetupTray();
            SystemEvents.DisplaySettingsChanged+=OnDisplayChanged;
            using(var mouse=new MouseInput()) {
                // Raw motion can precede the new cursor sample. Let Step see
                // the pose that was on screen when the movement began.
                mouse.Motion+=delegate { if(paused) return; mouseEventThisFrame=true; if(!bongoMode) yarn.Set(false); wake=rawMotion=true; };
                mouse.KeyDown+=delegate(ushort vkey,ushort makeCode,bool isE0) {
                    if(locked || paused || !bongoMode) return;
                    double now=timer.Elapsed.TotalSeconds;
                    if(bongo.OnKeyDown(vkey,makeCode,isE0,now)) {
                        bongoCountDirty=true;
                        wake=true;
                        if(sound.Enabled && bongoSoundStyle!=SoundEngine.BongoSoundMute) {
                            if(audioProbe!=null && bongoMusicSoundTime<=0.8) audioProbe.SuppressSelf(.18);
                            sound.PlayBongoKey(bongoSoundStyle);
                        }
                    }
                };
                mouse.KeyUp+=delegate(ushort vkey,ushort makeCode,bool isE0) {
                    if(locked || paused || !bongoMode) return;
                    bongo.OnKeyUp(vkey,makeCode,isE0,timer.Elapsed.TotalSeconds);
                    wake=true;
                };
                mouse.ButtonDown+=delegate(string rawButton) {
                    mouseEventThisFrame=true;
                    if(locked || paused || moodDialogOpen || tray.ContextMenuStrip.Visible) return;
                    string button=MapLogicalButton(rawButton);
                    double now=timer.Elapsed.TotalSeconds;
                    if(bongoMode) {
                        if(bongo.OnMouseDown(button,now)) {
                            bongoCountDirty=true;
                            wake=true;
                            if(sound.Enabled && bongoSoundStyle!=SoundEngine.BongoSoundMute) {
                                if(audioProbe!=null && bongoMusicSoundTime<=0.8) audioProbe.SuppressSelf(.18);
                                sound.PlayBongoClick(bongoSoundStyle,button=="R");
                            }
                        }
                        return;
                    }
                    Wake();
                    var p=Cursor.Position;
                    var hit=button=="L" && tugEnabled && !motion.Stunned?ResizeProbe.HitTest(p.X,p.Y):null;
                    IconHitInfo iconInfo=new IconHitInfo();
                    if(button=="L" && iconsEnabled && hit==null && !motion.Stunned)
                        DesktopIconProbe.HitTest(p.X,p.Y,out iconInfo,Handle,false);
                    if(button=="L") {
                        leftDownPos=p;
                        leftDownCanRetryIcon=iconsEnabled && hit==null && !motion.Stunned && !iconInfo.Hit;
                    }
                    float curScale=SafeDpiScale();
                    bool onCaption=false;
                    WindowEdgeInfo neighborWin=new WindowEdgeInfo();
                    if(button=="L" && hit==null && !iconInfo.Hit && !motion.Stunned &&
                       motion.WinPerchStage==WindowPerchStage.Perched && motion.WinPerchAnchor==PerchAnchorKind.WindowTop) {
                        onCaption=WindowPerchProbe.IsOnWindowCaption(motion.WindowPerchHwnd,p,motion.WinPerchRect,curScale);
                        if(!onCaption && !motion.WinPerchRect.Contains(p))
                            neighborWin=WindowPerchProbe.QueryNeighborAtPoint(p,Handle,motion.WindowPerchHwnd,
                                Screen.FromPoint(p).Bounds,curScale);
                    }
                    if(button=="L" && (hit!=null || CatCursor.Current()==CatCursor.Move)) CursorHider.SetPressed(true);
                    motion.Press(button,p,now,hit==null?0:hit.HT,iconInfo,onCaption,neighborWin);
                };
                mouse.ButtonUp+=delegate(string rawButton) {
                    mouseEventThisFrame=true;
                    if(locked || paused) return;
                    string button=MapLogicalButton(rawButton);
                    if(bongoMode) {
                        bongo.OnMouseUp(button);
                        wake=true;
                        return;
                    }
                    bool menuOpen=moodDialogOpen || tray.ContextMenuStrip.Visible;
                    if(!menuOpen) Wake();
                    if(controlProbe!=null) controlProbe.Invalidate();
                    if(button=="L") {
                        leftDownCanRetryIcon=false;
                        CursorHider.SetPressed(false);
                        if(!menuOpen || motion.IconHolding || motion.IconDragging || motion.EdgeHolding)
                            motion.Release(Cursor.Position,timer.Elapsed.TotalSeconds);
                    }
                };
                mouse.Wheel+=delegate(int delta) {
                    mouseEventThisFrame=true;
                    if(locked || paused || moodDialogOpen || tray.ContextMenuStrip.Visible) return;
                    if(bongoMode) {
                        bongo.OnWheel(delta,timer.Elapsed.TotalSeconds);
                        wake=true;
                        return;
                    }
                    Wake();
                    if(controlProbe!=null) controlProbe.Invalidate();
                    motion.Scroll(delta,timer.Elapsed.TotalSeconds,Cursor.Position);
                };
                mouse.HWheel+=delegate(int delta) { mouseEventThisFrame=true; if(!paused) Wake(); };
                try { mouse.Start(); }
                catch(System.ComponentModel.Win32Exception) {
                    play.Enabled=false;
                    tray.ShowBalloonTip(4000,motion.Breed.Name,"鼠标事件不可用，保留位置跟随。",ToolTipIcon.Warning);
                }
                IntPtr window=Handle;
                bool subscribed=WTSRegisterSessionNotification(window,0); // Current session only.
                controlProbe=new ControlProbe();
                audioProbe=new AudioBeatProbe { Enabled=musicEnabled && !paused };
                try {
                    if(!paused && !bongoMode && pointerMenu.Checked) EnablePointer();
                    if(paused) Native.ShowWindow(Handle,Native.SW_HIDE);
                    UpdateWindowInteractivity();
                    Animate();
                } finally {
                    if(bongoCountDirty) SaveBongoCount();
                    SystemEvents.DisplaySettingsChanged-=OnDisplayChanged;
                    if(controlProbe!=null) { controlProbe.Dispose(); controlProbe=null; }
                    if(audioProbe!=null) { audioProbe.Dispose(); audioProbe=null; }
                    sound.Dispose();
                    yarn.Dispose();
                    CursorHider.Show();
                    if(subscribed) WTSUnRegisterSessionNotification(window);
                }
            }
        }

        bool wake,rawMotion;
        string queuedAnimalAction;
        void Wake() { queuedAnimalAction=null; yarn.Set(false); wake=true; motion.InterruptLife(); }

        [StructLayout(LayoutKind.Sequential)]
        struct LastInput { public uint size,tick; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput input);

        static bool ReadInput(out uint tick)
        {
            var input=new LastInput { size=8 };
            bool ok=GetLastInputInfo(ref input);
            tick=input.tick;
            return ok;
        }

        void Animate()
        {
            Point cursor=Cursor.Position;
            Rectangle area=Screen.FromPoint(cursor).Bounds;
            float initScale=Math.Min(1.48f,Native.GetDpiForWindow(Handle)/96f)*PetScales[sizeIndex];
            motion.X=Math.Max(area.Left+40*initScale,Math.Min(area.Right-40*initScale,cursor.X-56*initScale));
            motion.Y=Math.Max(area.Top+92*initScale,Math.Min(area.Bottom-22*initScale,cursor.Y-12*initScale));
            bool first=true,hasInputTick=false;
            uint inputTick=0;
            double next=0,controlStillTime=0,nextWinProbe=0,nextFocusProbe=0;
            bool prevPrimaryDown=false;
            Point prevControlCursor=cursor;
            WindowEdgeInfo cachedWinEdge=new WindowEdgeInfo();
            while(!exit && !IsDisposed) {
                Application.DoEvents();
                if(exit || IsDisposed) break;
                if(locked || paused) {
                    MsgWaitForMultipleObjectsEx(0,IntPtr.Zero,paused?250u:1000u,0x4ff,4);
                    last=timer.Elapsed.TotalSeconds;
                    continue;
                }
                double now=timer.Elapsed.TotalSeconds;
                Point latest=Cursor.Position;
                if(wake || latest!=cursor) next=Math.Min(next,last+1.0/60);
                if(now<next) {
                    double wait=next-now;
                    if(motion.Resting) wait=Math.Min(.008,wait);
                    MsgWaitForMultipleObjectsEx(0,IntPtr.Zero,(uint)Math.Ceiling(wait*1000),0x4ff,4);
                    continue;
                }
                bool moved=rawMotion || latest!=cursor;
                bool hadMouse=moved || mouseEventThisFrame;
                wake=rawMotion=mouseEventThisFrame=false;
                double dt=Math.Min(.05,Math.Max(.001,now-last));
                last=now;
                cursor=latest;
                if(pointerRestoreRetries>0 && !locked && !paused && now>=nextPointerRestore) {
                    if(pointerMenu==null || !pointerMenu.Checked) pointerRestoreRetries=0;
                    else {
                        CursorHider.SetCoat(motion.BreedKey);
                        if(CursorHider.UseCatTheme()) pointerRestoreRetries=0;
                        else if(--pointerRestoreRetries==0) EnablePointer();
                        else nextPointerRestore=now+.25;
                    }
                }
                float scale=SafeDpiScale();
                bool changed=displayChanged || !area.Contains(cursor);
                displayChanged=false;
                if(changed) area=Screen.FromPoint(cursor).Bounds;
                if(bongoMode) {
                    if(audioProbe!=null) audioProbe.Enabled=musicEnabled && !paused && !locked;
                    float bPeak=0f,bBass=0f;
                    if(musicEnabled && audioProbe!=null && !paused && !locked) {
                        bool hasSpec=audioProbe.TryReadFrame(out bPeak,out bBass,audioBandsBuf);
                        float bSpecFlux=0f;
                        if(hasSpec) {
                            for(int bi=0;bi<12;bi++) {
                                float d=audioBandsBuf[bi]-bongoPrevBands[bi];
                                if(d>0f) bSpecFlux+=d;
                                bongoPrevBands[bi]=audioBandsBuf[bi];
                            }
                        }
                        float bSrc=hasSpec?bBass:bPeak;
                        bongoBassEma+=(bSrc-bongoBassEma)*(1f-(float)Math.Exp(-dt/0.16));
                        if(bPeak>0.010f || bSrc>0.018f) bongoMusicSoundTime=Math.Min(4.0,bongoMusicSoundTime+dt);
                        else bongoMusicSoundTime=Math.Max(0.0,bongoMusicSoundTime-dt*1.5);
                        float satScale=1.24f-0.16f*Math.Min(1f,bongoBassEma);
                        bool bBeat=(bSrc>Math.Max(0.030f,bongoBassEma*satScale) || (hasSpec && bSpecFlux>0.24f)) && now-bongoLastBeat>0.26;
                        bool bSteady=bongoMusicSoundTime>0.55 && (bPeak>0.016f || bSrc>0.022f) && now-bongoLastBeat>0.56;
                        if(bBeat || bSteady) {
                            bongoMusicBeat=bBeat?1f:0.72f;
                            bongoLastBeat=now;
                        }
                    } else {
                        bongoMusicSoundTime=0.0;
                        for(int bi=0;bi<16;bi++) bongoPrevBands[bi]=0f;
                    }
                    bongoMusicBeat=Math.Max(0f,bongoMusicBeat-(float)dt*3.6f);
                    bool bMusicOn=bongoMusicSoundTime>0.55;
                    if(bongoMotion.BreedKey!=motion.BreedKey) bongoMotion.SetBreed(motion.BreedKey);
                    bongo.OnMouseMove(cursor,area,bongoMirror);
                    bongo.Step(now,dt,bMusicOn,bongoMusicBeat);
                    bongoMotion.PoseBongo(bongo,now,dt);
                    sound.SelectPet(motion.Breed);
                    sound.SetPurr(0f);
                    yarn.Set(false);
                    ResizeSurface(sizeIndex);
                    Rectangle safeWork=BongoSafeWorkArea();
                    if(hasCustomBongoPos) ClampBongoOffset(safeWork);
                    int winX=safeWork.Right-frame.Width+(hasCustomBongoPos?bongoOffsetX:0);
                    int winY=safeWork.Bottom-frame.Height+(hasCustomBongoPos?bongoOffsetY:0);
                    canvas.Clear(SKColors.Transparent);
                    bongoRender.Draw(canvas,render,bongoMotion,bongo,frame.Width,frame.Height,bongoCounter,bongoMirror,bongoDragUnlocked);
                    canvas.Flush();
                    // Hard-clip presentation to safeWork so Bongo never paints a single pixel over the taskbar.
                    if(!sprite.Present(Handle,frame.GetPixels(),safeWork,winX-safeWork.Left,winY-safeWork.Top,false)) {
                        restoreTop=true;
                        next=now+.15;
                        continue;
                    }
                    if(bongoCountDirty && now>=nextBongoCountSave) {
                        SaveBongoCount();
                        nextBongoCountSave=now+10.0;
                    }
                    MaintainTopmost(now,first);
                    first=false;
                    double bPeriod=bongo.SlowIdle?1.0/24:1.0/60;
                    next=Math.Max(next+bPeriod,now+bPeriod*.5);
                    continue;
                }
                bool primaryDown=PrimaryMouseDown();
                bool anyDown=AnyMouseButtonDown();
                motion.InputHeld=anyDown || moodDialogOpen || tray.ContextMenuStrip.Visible;
                if((motion.IconHolding || motion.IconDragging || motion.EdgeHolding) && !primaryDown) {
                    leftDownCanRetryIcon=false;
                    CursorHider.SetPressed(false);
                    motion.Release(cursor,now);
                } else if(CursorHider.IsPressed && !primaryDown) {
                    leftDownCanRetryIcon=false;
                    CursorHider.SetPressed(false);
                } else if(!primaryDown) {
                    leftDownCanRetryIcon=false;
                }
                // One-shot late-drag recovery: if Explorer was activating or an infotip tooltip
                // sat under WM_INPUT press, re-probe once as soon as drag motion begins.
                if(leftDownCanRetryIcon && primaryDown && iconsEnabled && !motion.IconHolding && !motion.IconDragging &&
                   !motion.EdgeHolding && !motion.Pulling && !motion.Stunned && !motion.WindowPerched) {
                    double ddx=cursor.X-leftDownPos.X, ddy=cursor.Y-leftDownPos.Y;
                    if(ddx*ddx+ddy*ddy>=36*scale*scale) {
                        leftDownCanRetryIcon=false;
                        IconHitInfo retryInfo;
                        if(DesktopIconProbe.HitTest(leftDownPos.X,leftDownPos.Y,out retryInfo,Handle,true))
                            motion.StartLateIconDrag(leftDownPos,retryInfo);
                    }
                }
                bool keyboardPulse=false;
                uint tick;
                if(ReadInput(out tick)) {
                    if(hasInputTick && inputTick!=tick && !hadMouse) {
                        if(!anyDown) keyboardPulse=true;
                        if(motion.AllowPlay) motion.InterruptLife();
                    }
                    inputTick=tick;
                    hasInputTick=true;
                } else if(motion.AllowPlay) {
                    motion.InputHeld=true;
                }
                if(controlsEnabled && controlProbe!=null && !motion.Pulling && !motion.IconDragging && !motion.ToyActive && !tray.ContextMenuStrip.Visible) {
                    double probeDx=cursor.X-prevControlCursor.X,probeDy=cursor.Y-prevControlCursor.Y;
                    double probeDist=Math.Sqrt(probeDx*probeDx+probeDy*probeDy);
                    prevControlCursor=cursor;
                    if(probeDist>12*scale && !primaryDown) {
                        // Active cursor travel across a browser/app: drop stale control hover immediately & skip wasted UIA IPC.
                        controlStillTime=0;
                        controlProbe.ClearHover();
                    } else if(probeDist>3.5*scale && !primaryDown) {
                        controlStillTime=0;
                    } else {
                        controlStillTime+=dt;
                        if(controlStillTime>=.06 || primaryDown || motion.SliderDragging)
                            controlProbe.Submit(cursor,Handle,scale,true);
                    }
                    // Pre-warm focused input/caret probe on click focus and refresh periodically during active typing.
                    bool clickFocus=primaryDown && !prevPrimaryDown;
                    if((keyboardPulse && now>=nextFocusProbe) || clickFocus || (motion.TypingAvoiding && now>=nextFocusProbe+.12)) {
                        controlProbe.SubmitFocus(Handle,scale,true);
                        nextFocusProbe=now+.22;
                    }
                    motion.SetControlHover(controlProbe.Latest,keyboardPulse,primaryDown);
                    motion.SetTypingFocus(controlProbe.LatestFocus,keyboardPulse);
                } else {
                    controlStillTime=0;
                    prevControlCursor=cursor;
                    if(controlProbe!=null) controlProbe.Submit(cursor,Handle,scale,false);
                    motion.SetControlHover(new ControlHitInfo(),false,false);
                    motion.SetTypingFocus(new TypingFocusInfo(),false);
                }
                prevPrimaryDown=primaryDown;
                if(perchEnabled && !motion.Pulling && !motion.IconDragging && !motion.ToyActive && !tray.ContextMenuStrip.Visible) {
                    Rectangle workArea=Screen.FromPoint(cursor).WorkingArea;
                    if(motion.WindowPerched && (motion.WindowPerchHwnd!=IntPtr.Zero || motion.WinPerchAnchor!=PerchAnchorKind.WindowTop)) {
                        // Lock perched companion tracking at full 60 Hz so dragging/switching windows never stutters.
                        cachedWinEdge=WindowPerchProbe.Track(motion.WindowPerchHwnd,motion.WinPerchAnchor,
                            motion.WinPerchEdgeSide,Handle,area,workArea,cursor,scale);
                        nextWinProbe=now+.08;
                    } else if(now>=nextWinProbe) {
                        cachedWinEdge=WindowPerchProbe.Query(Handle,area,workArea,cursor,scale);
                        nextWinProbe=now+.11;
                    }
                    motion.SetWindowEdge(cachedWinEdge);
                } else {
                    cachedWinEdge=new WindowEdgeInfo();
                    motion.SetWindowEdge(cachedWinEdge);
                }
                if(audioProbe!=null) audioProbe.Enabled=musicEnabled && !paused && !locked;
                float selfFloor=(sound.Enabled && !paused && !locked && motion.PurrIntensity>.01f)
                    ?Math.Min(.14f,motion.PurrIntensity*.22f):0f;
                if(musicEnabled && audioProbe!=null && !paused && !locked) {
                    float rawPeak,rawBass;
                    if(audioProbe.TryReadFrame(out rawPeak,out rawBass,audioBandsBuf))
                        motion.SetAudioFrame(Math.Max(0f,rawPeak-selfFloor),Math.Max(0f,rawBass-selfFloor),audioBandsBuf);
                    else
                        motion.SetAudioPeak(Math.Max(0f,rawPeak-selfFloor));
                } else {
                    motion.SetAudioPeak(0f);
                }
                if(moved) motion.PointerMoved();
                if(changed) {
                    motion.Reset();
                    motion.X=Math.Max(area.Left+40*scale,Math.Min(area.Right-40*scale,cursor.X-48*scale));
                    motion.Y=Math.Max(area.Top+92*scale,Math.Min(area.Bottom-22*scale,cursor.Y));
                }
                if(queuedAnimalAction!=null && !motion.InputHeld) {
                    motion.RequestAnimalAction(queuedAnimalAction);
                    queuedAnimalAction=null;
                }
                int x=cursor.X-(int)Math.Round(motion.X)+Side/2;
                int y=cursor.Y-(int)Math.Round(motion.Y)+Side/2;
                bool over=!first && !changed && x>=0 && y>=0 && x<Side && y<Side &&
                    frame.GetPixel(x,y).Alpha>180 && render.OnBody(x,y);
                motion.Step(cursor,now,dt,scale,area,over);
                sound.SelectPet(motion.Breed);
                if(motion.SoundMeowEvents!=lastMeowEv) {
                    lastMeowEv=motion.SoundMeowEvents;
                    if(audioProbe!=null && !motion.MusicListening) audioProbe.SuppressSelf(.55);
                    sound.PlayMeow(motion.Breed.VoicePitch*(.96+.08*motion.MoodEnergy-.04*motion.MoodSleepiness));
                }
                if(motion.SoundSwatEvents!=lastSwatEv) {
                    lastSwatEv=motion.SoundSwatEvents;
                    if(audioProbe!=null && !motion.MusicListening) audioProbe.SuppressSelf(.22);
                    sound.PlaySwat();
                }
                if(motion.SoundTugStartEvents!=lastTugStartEv) {
                    lastTugStartEv=motion.SoundTugStartEvents;
                    if(audioProbe!=null && !motion.MusicListening) audioProbe.SuppressSelf(.35);
                    sound.PlayTugStart();
                }
                if(motion.SoundTugEndEvents!=lastTugEndEv) {
                    lastTugEndEv=motion.SoundTugEndEvents;
                    if(audioProbe!=null && !motion.MusicListening) audioProbe.SuppressSelf(.35);
                    sound.PlayTugEnd();
                }
                if(motion.SoundPackEvents!=lastPackEv) {
                    lastPackEv=motion.SoundPackEvents;
                    if(audioProbe!=null && !motion.MusicListening) audioProbe.SuppressSelf(.35);
                    sound.PlayPack();
                }
                if(motion.SoundUnpackEvents!=lastUnpackEv) {
                    lastUnpackEv=motion.SoundUnpackEvents;
                    if(audioProbe!=null && !motion.MusicListening) audioProbe.SuppressSelf(.35);
                    sound.PlayUnpack();
                }
                if(motion.SoundTrillEvents!=lastTrillEv) {
                    lastTrillEv=motion.SoundTrillEvents;
                    if(audioProbe!=null && !motion.MusicListening) audioProbe.SuppressSelf(.42);
                    sound.PlayTrill(motion.Breed.VoicePitch);
                }
                if(motion.SoundChatterEvents!=lastChatterEv) {
                    lastChatterEv=motion.SoundChatterEvents;
                    if(audioProbe!=null && !motion.MusicListening) audioProbe.SuppressSelf(.45);
                    sound.PlayChatter(motion.Breed.VoicePitch);
                }
                sound.SetPurr((!paused && !locked)?motion.PurrIntensity:0f);
                bool playing=motion.AllowPlay && motion.ToyActive;
                yarn.Set(playing,motion.Toy);
                if(playing) yarn.Update(motion.Toy);
                PaintFrame(scale,area);
                if(!sprite.Present(Handle,frame.GetPixels(),area,(int)Math.Round(motion.X)-area.Left-Side/2,
                        (int)Math.Round(motion.Y)-area.Top-Side/2)) {
                    // Transient UpdateLayeredWindow failure (e.g. UAC Secure Desktop, RDP switch,
                    // monitor sleep/TDR, or empty rect intersection): back off gently instead of crashing.
                    restoreTop=true;
                    next=now+.15;
                    continue;
                }
                if(motion.ToyActive && motion.ToyPoint!=cursor) {
                    Point point=motion.ToyPoint;
                    uint postTick;
                    // Never overwrite input received during rendering.
                    if(!motion.AllowPlay || !area.Contains(point) || !ReadInput(out postTick) || postTick!=inputTick ||
                       AnyMouseButtonDown() || Cursor.Position!=cursor ||
                       !Native.SetCursorPos(point.X,point.Y)) Wake();
                    else cursor=point;
                }
                MaintainTopmost(now,first);
                first=false;
                double period=motion.SlowIdle?1.0/24:1.0/60;
                next=Math.Max(next+period,now+period*.5);
            }
        }

        static void Save(SKBitmap image,string file)
        {
            using(var encoded=image.Encode(SKEncodedImageFormat.Png,100))
            using(var stream=File.Create(file)) encoded.SaveTo(stream);
        }

        static void Export(string dir,bool sequence)
        {
            Directory.CreateDirectory(dir);
            var pose=new Motion();
            using(var r=new Renderer())
            using(var bitmap=new SKBitmap(1140,660))
            using(var g=new SKCanvas(bitmap)) {
                double[] angles={0,.8,Math.PI/2,Math.PI};
                g.Clear(new SKColor(230,222,214));
                for(int k=0;k<3;k++) for(int a=0;a<4;a++) {
                    pose.Clip(k,.25,angles[a]);
                    r.Draw(g,pose,128+a*287,184+k*218,2.25f);
                }
                Save(bitmap,Path.Combine(dir,"native.png"));
                if(!sequence) return;
                using(var image=new SKBitmap(320,320))
                using(var c=new SKCanvas(image)) {
                    for(int k=0;k<3;k++) for(int n=0;n<120;n++) {
                        double time=n/60.0;
                        pose.Clip(k,time/(k==0?4:k==1?.72:.44),k==0?0:Math.PI/2);
                        c.Clear(SKColors.Transparent);
                        r.Draw(c,pose,160,235,2);
                        Save(image,Path.Combine(dir,k+"-"+n+".png"));
                    }
                }
            }
        }

        void VerifyTopmost()
        {
            // Two empty layered windows, without any visible pixels or input.
            var other=new NativeWindow();
            other.CreateHandle(new CreateParams {
                Style=unchecked((int)0x80000000),Width=1,Height=1,
                ExStyle=Native.WS_EX_LAYERED|Native.WS_EX_TRANSPARENT|Native.WS_EX_NOACTIVATE|Native.WS_EX_TOOLWINDOW
            });
            try {
                MaintainTopmost(0,true);
                Native.RECT r;
                if(!Native.GetWindowRect(Handle,out r) ||
                   !Native.SetWindowPos(other.Handle,Native.HWND_TOPMOST,r.Left,r.Top,1,1,Native.SWP_NOACTIVATE|Native.SWP_SHOWWINDOW) ||
                   CoveringWindow()!=other.Handle) throw new Exception("Overlay overlap setup failed");
                MaintainTopmost(.2,false);
                if(CoveringWindow()==other.Handle) throw new Exception("Overlay stayed behind a topmost popup");
                var msg=Message.Create(Handle,WM_WTSSESSION_CHANGE,new IntPtr(WTS_SESSION_LOCK),IntPtr.Zero);
                WndProc(ref msg);
                if(!locked) throw new Exception("Missed session lock");
                Native.SetWindowPos(Handle,new IntPtr(-2),0,0,0,0,RaiseFlags); // HWND_NOTOPMOST
                MaintainTopmost(2,false);
                if((Native.GetWindowLong(Handle,Native.GWL_EXSTYLE)&WS_EX_TOPMOST)!=0)
                    throw new Exception("Raised overlay while locked");
                msg=Message.Create(Handle,WM_WTSSESSION_CHANGE,new IntPtr(WTS_SESSION_UNLOCK),IntPtr.Zero);
                WndProc(ref msg);
                MaintainTopmost(2.01,false);
                if(locked || (Native.GetWindowLong(Handle,Native.GWL_EXSTYLE)&WS_EX_TOPMOST)==0 ||
                   CoveringWindow()==other.Handle) throw new Exception("Overlay did not recover after unlock");
            } finally {
                Native.ShowWindow(Handle,Native.SW_HIDE);
                other.DestroyHandle();
            }
        }

        [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr cursor,out CatCursor.Info info);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr dc,IntPtr bmp,uint start,uint lines,byte[] bits,ref CursorBitmapInfo info,uint usage);

        [StructLayout(LayoutKind.Sequential)]
        struct CursorBitmapInfo
        {
            public uint size;
            public int width,height;
            public ushort planes,depth;
            public uint compression,imageSize;
            public int xppm,yppm;
            public uint used,important;
        }

        static byte[] ReadCursorPixels(IntPtr colorBitmap,int side)
        {
            IntPtr dc=CreateCompatibleDC(IntPtr.Zero);
            if(dc==IntPtr.Zero) throw new Exception("CreateCompatibleDC failed");
            try {
                byte[] bits=new byte[side*side*4];
                var info=new CursorBitmapInfo {
                    size=40,width=side,height=-side,planes=1,depth=32 // negative height = top-down
                };
                if(GetDIBits(dc,colorBitmap,0,(uint)side,bits,ref info,0)!=side)
                    throw new Exception("GetDIBits failed");
                return bits;
            } finally { DeleteDC(dc); }
        }

        static double QuadrantLuma(byte[] bits,int side,int x0,int y0,int x1,int y1)
        {
            double sum=0; int count=0;
            for(int y=y0;y<y1;y++) for(int x=x0;x<x1;x++) {
                int i=(y*side+x)*4;
                if(bits[i+3]<200) continue;
                sum+=0.114*bits[i]+0.587*bits[i+1]+0.299*bits[i+2];
                count++;
            }
            return count>0?sum/count:0;
        }

        static void SaveYarnPreview(string file)
        {
            // Render an 8-frame rolling/bouncing/squashing sequence over light and dark backdrops.
            const int frames=8,big=80,small=40,gap=12,pad=16;
            int w=pad*2+frames*big+(frames-1)*gap;
            int h=pad*2+(big+10+small)*2+24;
            using(var sheet=new SKBitmap(w,h,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var g=new SKCanvas(sheet)) {
                g.Clear(new SKColor(250,248,243));
                using(var dark=new SKPaint { Color=new SKColor(38,37,44) })
                    g.DrawRect(0,h/2f,w,h/2f,dark);
                ToyState[] poses=new ToyState[frames];
                ToyState m=ToyState.Identity();
                for(int f=0;f<frames;f++) {
                    ToyState st=m;
                    st.TailAngle=f==0?0.78f:(float)(Math.PI+Math.Sin(f*.8)*.25);
                    st.TailWave=f*1.15f;
                    st.TailCurl=f==0||f==7?1f:(f<3?0.12f:0.35f);
                    if(f==1) { st.SquashX=1.10f; st.SquashY=0.915f; st.SquashAngle=-0.22f; }
                    else if(f==4) { st.SquashX=1.13f; st.SquashY=0.88f; st.SquashAngle=0f; }
                    else if(f==6) { st.SquashX=1.06f; st.SquashY=0.945f; st.SquashAngle=0f; }
                    poses[f]=st;
                    m=ToyState.Multiply(ToyState.FromAxisAngle(f<4?0f:-0.4f,1f,0.12f,0.58f),m);
                    m.Orthonormalize();
                }
                for(int row=0;row<2;row++) {
                    float yBig=row==0?pad:h/2f+pad;
                    float ySmall=yBig+big+10;
                    for(int f=0;f<frames;f++) {
                        float x=pad+f*(big+gap);
                        using(var imgBig=YarnCursor.RenderBitmap(poses[f],big))
                        using(var imgSmall=YarnCursor.RenderBitmap(poses[f],small)) {
                            g.DrawBitmap(imgBig,x,yBig);
                            g.DrawBitmap(imgSmall,x+(big-small)/2f,ySmall);
                        }
                    }
                }
                Save(sheet,file+".yarn.png");
            }
            // Render all 8 breed-themed 3D yarn balls over light and dark halves and verify uniqueness.
            var yarnHashes=new System.Collections.Generic.HashSet<int>();
            int bw=16*2+CatCursor.Breeds.Length*64+(CatCursor.Breeds.Length-1)*10;
            int bh=16*2+64*2+20;
            using(var bsheet=new SKBitmap(bw,bh,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var bg=new SKCanvas(bsheet)) {
                bg.Clear(new SKColor(250,248,243));
                using(var dark=new SKPaint { Color=new SKColor(38,37,44) })
                    bg.DrawRect(0,bh/2f,bw,bh/2f,dark);
                ToyState rollPose=ToyState.Multiply(ToyState.FromAxisAngle(0.25f,0.9f,0.1f,0.85f),ToyState.Identity());
                rollPose.Orthonormalize();
                rollPose.TailAngle=0.68f; rollPose.TailCurl=0.85f;
                for(int i=0;i<CatCursor.Breeds.Length;i++) {
                    string coat=CatCursor.Breeds[i];
                    using(var yimg=YarnCursor.RenderBitmap(rollPose,64,coat)) {
                        if(yimg.GetPixel(32,32).Alpha<200 || yimg.GetPixel(0,0).Alpha>0)
                            throw new Exception("Breed yarn render misaligned: "+coat);
                        int yh=17;
                        for(int py=16;py<48;py+=2) for(int px=16;px<48;px+=2) {
                            SKColor pc=yimg.GetPixel(px,py);
                            if(pc.Alpha<180) continue;
                            yh=unchecked(yh*31+(pc.Red>>3)*1024+(pc.Green>>3)*32+(pc.Blue>>3));
                        }
                        yarnHashes.Add(yh);
                        float x=16+i*74;
                        bg.DrawBitmap(yimg,x,16);
                        bg.DrawBitmap(yimg,x,bh/2f+10);
                    }
                }
                if(yarnHashes.Count!=CatCursor.Breeds.Length)
                    throw new Exception("Not all breed yarn balls produced distinct palettes");
                Save(bsheet,file+".breed-yarns.png");
            }
        }

        static void SaveBreedCursorPreview(string file)
        {
            uint[] roles={CatCursor.Arrow,CatCursor.Link,CatCursor.Text,CatCursor.WE,CatCursor.Move,CatCursor.Move};
            bool[] pressed={false,false,false,false,false,true};
            const int curSide=48,gap=8,pad=14;
            int halfW=pad*2+roles.Length*curSide+(roles.Length-1)*gap;
            int w=halfW*2;
            int h=pad*2+CatCursor.Breeds.Length*(curSide+gap)-gap;
            using(var sheet=new SKBitmap(w,h,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var g=new SKCanvas(sheet)) {
                g.Clear(new SKColor(247,244,238));
                using(var dark=new SKPaint { Color=new SKColor(35,34,42) })
                    g.DrawRect(halfW,0,halfW,h,dark);
                for(int r=0;r<CatCursor.Breeds.Length;r++) {
                    string coat=CatCursor.Breeds[r];
                    int y=pad+r*(curSide+gap);
                    for(int c=0;c<roles.Length;c++) {
                        using(var bmp=CatCursor.Draw(roles[c],pressed[c],curSide,coat))
                        using(var sk=new SKBitmap(curSide,curSide,SKColorType.Bgra8888,SKAlphaType.Unpremul)) {
                            for(int py=0;py<curSide;py++) for(int px=0;px<curSide;px++) {
                                Color col=bmp.GetPixel(px,py);
                                sk.SetPixel(px,py,new SKColor(col.R,col.G,col.B,col.A));
                            }
                            int x=pad+c*(curSide+gap);
                            g.DrawBitmap(sk,x,y);
                            g.DrawBitmap(sk,halfW+x,y);
                        }
                    }
                }
                Save(sheet,file+".breed-cursors.png");
            }
        }

        // Round-trip the real cursor objects without replacing the user's
        // system cursors during unattended verification.
        static void VerifyPointers(string file)
        {
            var arrowHashes=new System.Collections.Generic.HashSet<int>();
            var moveHashes=new System.Collections.Generic.HashSet<int>();
            foreach(string coat in CatCursor.Breeds) {
                int[] sizes=coat=="black"?new[]{32,40,48,64,96}:new[]{32,48,64};
                foreach(int side in sizes)
                foreach(uint id in CatCursor.Theme)
                foreach(bool pressed in new[]{false,true}) {
                    IntPtr cursor=CatCursor.Create(id,pressed,side,coat);
                    if(cursor==IntPtr.Zero) throw new Exception("Cursor creation failed: "+coat+"/"+id);
                    try {
                        CatCursor.Info info;
                        if(!GetIconInfo(cursor,out info)) throw new Exception("Cursor read failed");
                        try {
                            double x=id==CatCursor.Arrow?.05:id==CatCursor.Link?.3375:.5;
                            double y=id==CatCursor.Arrow || id==CatCursor.Link?.05:.5;
                            if(info.isIcon!=0 || info.color==IntPtr.Zero || info.mask==IntPtr.Zero ||
                               Math.Abs(info.x-side*x)>.51 || Math.Abs(info.y-side*y)>.51)
                                throw new Exception("Invalid cursor hotspot: "+coat+"/"+id);
                            using(var image=CatCursor.Draw(id,pressed,side,coat)) {
                                if(image.GetPixel(info.x,info.y).A<128 || image.GetPixel(0,side-1).A>0)
                                    throw new Exception("Misaligned cursor: "+coat+"/"+id);
                                if(side==48 && !pressed && (id==CatCursor.Arrow || id==CatCursor.Move)) {
                                    int h=17;
                                    for(int py=0;py<side;py+=2) for(int px=0;px<side;px+=2) {
                                        Color col=image.GetPixel(px,py);
                                        if(col.A<64) continue;
                                        h=unchecked(h*31+(col.R>>3)*1024+(col.G>>3)*32+(col.B>>3));
                                    }
                                    if(id==CatCursor.Arrow) arrowHashes.Add(h);
                                    else moveHashes.Add(h);
                                }
                            }
                        } finally {
                            if(info.mask!=IntPtr.Zero) CatCursor.DeleteObject(info.mask);
                            if(info.color!=IntPtr.Zero) CatCursor.DeleteObject(info.color);
                        }
                    } finally { Native.DestroyCursor(cursor); }
                }
            }
            if(arrowHashes.Count!=CatCursor.Breeds.Length || moveHashes.Count!=CatCursor.Breeds.Length)
                throw new Exception("Breed cursors did not produce 8 distinct themes");
            SaveBreedCursorPreview(file);

            // Verify dynamic 3D yarn-ball cursors across sizes, roll orientations, squash and tail angles.
            ToyState yarnIdle=ToyState.Identity();
            ToyState yarnRight=ToyState.Multiply(ToyState.FromAxisAngle(0,1,0,1.3f),yarnIdle);
            yarnRight.TailAngle=(float)Math.PI; yarnRight.TailCurl=0; yarnRight.TailWave=1.2f;
            ToyState yarnLeft=ToyState.Multiply(ToyState.FromAxisAngle(0,-1,0,1.3f),yarnIdle);
            yarnLeft.TailAngle=0; yarnLeft.TailCurl=0.1f; yarnLeft.TailWave=2.1f;
            ToyState yarnUp=ToyState.Multiply(ToyState.FromAxisAngle(1,0,0,1.3f),yarnIdle);
            yarnUp.TailAngle=(float)(Math.PI/2); yarnUp.TailCurl=0; yarnUp.TailWave=0.7f;
            ToyState yarnStretch=yarnRight;
            yarnStretch.SquashX=1.10f; yarnStretch.SquashY=0.915f; yarnStretch.SquashAngle=0.6f; yarnStretch.TailAngle=-2.5f;
            ToyState yarnSquash=yarnIdle;
            yarnSquash.SquashX=1.13f; yarnSquash.SquashY=0.88f; yarnSquash.SquashAngle=0; yarnSquash.TailAngle=-1.6f; yarnSquash.TailCurl=0.4f;
            ToyState[] yarnPoses={yarnIdle,yarnRight,yarnLeft,yarnUp,yarnStretch,yarnSquash};
            foreach(int side in new[]{32,40,48,64,96}) {
                byte[] baseBits=null,rightBits=null;
                for(int p=0;p<yarnPoses.Length;p++) {
                    IntPtr cursor=YarnCursor.CreateCursor(yarnPoses[p],side);
                    if(cursor==IntPtr.Zero) throw new Exception("Yarn cursor creation failed at side "+side);
                    try {
                        CatCursor.Info info;
                        if(!GetIconInfo(cursor,out info)) throw new Exception("Yarn cursor read failed");
                        try {
                            if(info.isIcon!=0 || info.color==IntPtr.Zero || info.mask==IntPtr.Zero ||
                               info.x!=side/2 || info.y!=side/2)
                                throw new Exception("Invalid yarn cursor hotspot at side "+side);
                            byte[] bits=ReadCursorPixels(info.color,side);
                            int mid=(info.y*side+info.x)*4;
                            if(bits[mid+3]<128) throw new Exception("Transparent yarn center at side "+side);
                            int[] corners={0,(side-1)*4,(side-1)*side*4,(side*side-1)*4};
                            foreach(int ci in corners)
                                if(bits[ci+3]>0) throw new Exception("Clipped yarn corner at side "+side+" pose "+p);
                            if(p==0) {
                                baseBits=bits;
                                int q0=side/4,q1=side/2,q2=side*3/4;
                                double tl=QuadrantLuma(bits,side,q0,q0,q1,q1);
                                double br=QuadrantLuma(bits,side,q1,q1,q2,q2);
                                if(tl<=br) throw new Exception("Yarn DIB orientation appears inverted at side "+side);
                            } else if(p==1) rightBits=bits;
                        } finally {
                            if(info.mask!=IntPtr.Zero) CatCursor.DeleteObject(info.mask);
                            if(info.color!=IntPtr.Zero) CatCursor.DeleteObject(info.color);
                        }
                    } finally { Native.DestroyCursor(cursor); }
                }
                int diff=0;
                int r0=side*3/10,r1=side*7/10;
                for(int y=r0;y<r1;y++) for(int x=r0;x<r1;x++) {
                    int i=(y*side+x)*4;
                    if(Math.Abs(baseBits[i]-rightBits[i])+Math.Abs(baseBits[i+1]-rightBits[i+1])+Math.Abs(baseBits[i+2]-rightBits[i+2])>30)
                        diff++;
                }
                if(diff<(r1-r0)*(r1-r0)/10) throw new Exception("Yarn cursor did not visibly roll at side "+side);
            }
            // Verify tail stays strictly inside bounds across 4 quadrants.
            foreach(float a in new[]{0.4f,2.0f,3.6f,5.2f}) {
                ToyState t=yarnIdle; t.TailAngle=a; t.TailCurl=0.0f; t.TailWave=1.5f;
                using(var img=YarnCursor.RenderBitmap(t,40))
                    if(img.GetPixel(0,0).Alpha>0 || img.GetPixel(39,0).Alpha>0 ||
                       img.GetPixel(0,39).Alpha>0 || img.GetPixel(39,39).Alpha>0)
                        throw new Exception("Yarn tail clipped corner at angle "+a);
            }
            // Anti-flicker sweep: 3-degree steps across a full revolution around
            // X, Y and diagonal axes must not pop across BuildBandMask boundaries.
            foreach(float[] axis in new[]{new[]{1f,0f,0f},new[]{0f,1f,0f},new[]{0.7f,0.7f,0.15f}}) {
                ToyState cur=yarnIdle;
                byte[] prev=null;
                int maxChange=0;
                var deltas=new int[119];
                int worstStep=0;
                for(int step=0;step<120;step++) {
                    using(var img=YarnCursor.RenderBitmap(cur,40)) {
                        byte[] now=img.Bytes;
                        if(prev!=null) {
                            int changedPx=0;
                            for(int y=8;y<32;y++) for(int x=8;x<32;x++) {
                                int i=(y*40+x)*4;
                                if(Math.Abs(now[i]-prev[i])+Math.Abs(now[i+1]-prev[i+1])+Math.Abs(now[i+2]-prev[i+2])>90)
                                    changedPx++;
                            }
                            deltas[step-1]=changedPx;
                            if(changedPx>maxChange) { maxChange=changedPx; worstStep=step; }
                        }
                        prev=now;
                    }
                    cur=ToyState.Multiply(ToyState.FromAxisAngle(axis[0],axis[1],axis[2],(float)(Math.PI/60)),cur);
                    cur.Orthonormalize();
                }
                Array.Sort(deltas);
                int median=deltas[deltas.Length/2];
                if(maxChange>180 || maxChange>median*2+25)
                    throw new Exception("Yarn band discontinuity detected (maxChange="+maxChange+", median="+median+", step="+worstStep+", axis="+axis[0]+","+axis[1]+")");
            }
            // Anti-flicker sweep: TailCurl 0 -> 1 in 0.05 steps must be continuous.
            {
                byte[] prev=null;
                int maxTailChange=0;
                for(int step=0;step<=20;step++) {
                    ToyState t=yarnIdle; t.TailAngle=0.78f; t.TailWave=0.8f; t.TailCurl=step*0.05f;
                    using(var img=YarnCursor.RenderBitmap(t,40)) {
                        byte[] now=img.Bytes;
                        if(prev!=null) {
                            int changedPx=0;
                            for(int i=0;i<now.Length;i+=4)
                                if(Math.Abs(now[i]-prev[i])+Math.Abs(now[i+1]-prev[i+1])+Math.Abs(now[i+2]-prev[i+2])+Math.Abs(now[i+3]-prev[i+3])>90)
                                    changedPx++;
                            if(changedPx>maxTailChange) maxTailChange=changedPx;
                        }
                        prev=now;
                    }
                }
                if(maxTailChange>45) throw new Exception("Yarn tail discontinuity detected (maxTailChange="+maxTailChange+")");
            }
            SaveYarnPreview(file);

            // Use real cursor handles but simulate the system slot writes.
            // Check normal restoration, no per-frame reinstallation, per-slot
            // live updates, skipping non-theme slots, and rollback on failure.
            foreach(int failAt in new[]{-1,3}) {
                int attempts=0,slotWrites=0;
                uint active=CatCursor.Arrow,lastSlot=0;
                bool inUpdate=false;
                var changed=new System.Collections.Generic.HashSet<uint>();
                var ball=new YarnCursor(delegate(IntPtr handle,uint slot) {
                    if(attempts++==failAt) return false;
                    slotWrites++;
                    lastSlot=slot;
                    if(inUpdate) changed.Add(slot);
                    else if(!changed.Add(slot)) changed.Remove(slot);
                    if(!Native.DestroyCursor(handle)) throw new Exception("Invalid private cursor copy");
                    return true;
                },delegate { return active; });
                try {
                    ToyState s0=yarnIdle; s0.Revision=1;
                    ToyState s1=yarnRight; s1.Revision=2;
                    ToyState s2=yarnLeft; s2.Revision=3;
                    ball.Set(true,s0);
                    ball.Set(true,s0);
                    if(changed.Count!=(failAt<0?CatCursor.Theme.Length:0)) throw new Exception("Incomplete yarn transaction");
                    if(failAt<0) {
                        slotWrites=0;
                        inUpdate=true;
                        ball.Update(s0);
                        if(slotWrites!=0) throw new Exception("Yarn updated unchanged revision");
                        ball.Update(s1);
                        if(slotWrites!=1 || lastSlot!=CatCursor.Arrow)
                            throw new Exception("Yarn should update only the active Arrow slot");
                        ball.Update(s1);
                        if(slotWrites!=1) throw new Exception("Yarn re-wrote active slot with same revision");
                        active=CatCursor.Text;
                        ball.Update(s1);
                        if(slotWrites!=2 || lastSlot!=CatCursor.Text) throw new Exception("Yarn missed newly active Text slot");
                        active=0;
                        ball.Update(s2);
                        if(slotWrites!=2) throw new Exception("Yarn overwrote a non-theme cursor");
                        inUpdate=false;
                        ball.Set(false);
                        ball.Set(false);
                        if(changed.Count!=0 || attempts!=2*CatCursor.Theme.Length+2)
                            throw new Exception("Yarn did not restore the original cursor slots");
                        // Session lock suspends without permanently disposing Skia state.
                        ball.Set(true,s0);
                        ball.Suspend();
                        if(changed.Count!=0) throw new Exception("Yarn suspend did not restore slots");
                        ball.Set(true,s1);
                        if(changed.Count!=CatCursor.Theme.Length) throw new Exception("Yarn failed to reactivate after suspend");
                        slotWrites=0; active=CatCursor.Arrow; inUpdate=true;
                        ball.Update(s2);
                        if(slotWrites!=1 || lastSlot!=CatCursor.Arrow)
                            throw new Exception("Yarn failed to animate after suspend/unlock");
                        inUpdate=false;
                        ball.Set(false);
                        if(changed.Count!=0) throw new Exception("Yarn failed to restore after post-suspend run");
                    } else {
                        inUpdate=true;
                        ball.Update(s1);
                        inUpdate=false;
                        ball.Set(false);
                        if(changed.Count!=0 || attempts!=2*failAt+1)
                            throw new Exception("Yarn rollback failed");
                    }
                } finally { ball.Dispose(); }
            }
        }

        void Verify(string file)
        {
            var bounds=new Rectangle(-1280,0,1280,800);
            VerifyPointers(file);
            VerifyTopmost();
            var style=Native.GetWindowLong(Handle,Native.GWL_EXSTYLE);
            int required=Native.WS_EX_TRANSPARENT|Native.WS_EX_LAYERED|Native.WS_EX_NOACTIVATE;
            if((style&required)!=required) throw new Exception("Overlay style mismatch");
            using(var input=new MouseInput()) {
                int buttons=0,scroll=0;
                input.ButtonDown+=delegate(string b) { if(b=="L") buttons++; };
                input.ButtonUp+=delegate(string b) { if(b=="L") buttons++; };
                input.Wheel+=delegate(int delta) { scroll=delta; };
                input.Start();
                input.Dispatch(1,0); input.Dispatch(2,0);
                input.Dispatch(0x400,unchecked((ushort)-120));
                if(buttons!=2 || scroll!=-120) throw new Exception("Mouse dispatch failed");
            }
            int frames=0;
            string sizeTest=Path.GetFullPath(file)+".size.txt";
            using(var sizes=SizeMenu(sizeTest)) {
                if(sizes.DropDownItems.Count!=3 || !((ToolStripMenuItem)sizes.DropDownItems[1]).Checked || Side!=368)
                    throw new Exception("Default size mismatch");
                for(int index=0;index<PetScales.Length;index++) {
                    sizes.DropDownItems[index].PerformClick();
                    if(sizeIndex!=index || SavedSize(sizeTest)!=index)
                        throw new Exception("Size selection was not saved");
                    for(int k=0;k<3;k++)
                        if(((ToolStripMenuItem)sizes.DropDownItems[k]).Checked!=(index==k))
                            throw new Exception("Size menu checkmark mismatch");
                    frames+=VerifyScale(bounds,PetScales[index]);
                    frames+=VerifyScale(bounds,PetScales[index]*1.48f);
                }
            }
            ResizeSurface(1);
            string moodTest=Path.GetFullPath(file)+".mood.txt";
            using(var moodMenu=MoodMenu(moodTest)) {
                if(!((ToolStripMenuItem)moodMenu.DropDownItems[0]).Checked)
                    throw new Exception("Default mood menu mismatch");
                for(int i=0;i<Motion.MoodPresets.Length;i++) {
                    moodMenu.DropDownItems[i].PerformClick();
                    if(motion.MoodMode!=Motion.MoodPresets[i].Value || SavedMood(moodTest)!=Motion.MoodPresets[i].Value)
                        throw new Exception("Mood selection was not saved");
                }
                motion.SetMood("12,34,56,78,90");
                RefreshMoodChecks(moodMenu);
                var customItem=(ToolStripMenuItem)moodMenu.DropDownItems[moodMenu.DropDownItems.Count-1];
                if(!customItem.Checked) throw new Exception("Custom mood checkmark not active");
                File.WriteAllText(moodTest,"101,0,0,0,0");
                if(SavedMood(moodTest)!="auto")
                    throw new Exception("Invalid mood file did not fall back");
                motion.SetBreed("black");
                motion.SetMood("auto");
            }
            // Verify procedural audio DSP waveforms offline (zero audio device touched).
            var tests=new System.Collections.Generic.List<float[]>{
                SoundEngine.BuildMeow(1.0,0.85),SoundEngine.BuildSwat(),
                SoundEngine.BuildTugStart(),SoundEngine.BuildTugEnd(),
                SoundEngine.BuildPack(),SoundEngine.BuildUnpack(),
                SoundEngine.BuildTrill(1.0),SoundEngine.BuildChatter(1.0),
                SoundEngine.BuildPurr(),
                SoundEngine.BuildBongoMech(11,1.0),SoundEngine.BuildBongoSlap(13,1.0),
                SoundEngine.BuildBongoClick(false),SoundEngine.BuildBongoClick(true)};
            foreach(var b in BreedSpec.All) if(b.Kind!=AnimalKind.Cat) {
                tests.Add(SoundEngine.BuildAnimalCall(b,false));
                tests.Add(SoundEngine.BuildAnimalCall(b,true));
                tests.Add(SoundEngine.BuildAnimalBreath(b));
            }
            foreach(var clip in tests) {
                if(clip==null || clip.Length<1000) throw new Exception("Audio clip too short");
                float peak=0;
                for(int k=0;k<clip.Length;k++) {
                    float a=Math.Abs(clip[k]);
                    if(float.IsNaN(a) || float.IsInfinity(a) || a>0.98f)
                        throw new Exception("Audio waveform invalid or clipped");
                    if(a>peak) peak=a;
                }
                if(peak<0.01f) throw new Exception("Audio clip is silent");
            }
            string coatTest=Path.GetFullPath(file)+".coat.txt";
            VerifyBreeds(file,coatTest,bounds);
            VerifyBongo(file);
            VerifyTrayMenu(file,coatTest,sizeTest,moodTest);
            string flagTest=Path.GetFullPath(file)+".flag.txt";
            SaveText(flagTest,"0");
            if(ReadFlag(flagTest,true)) throw new Exception("Flag 0 failed to read false");
            SaveText(flagTest,"1");
            if(!ReadFlag(flagTest,false)) throw new Exception("Flag 1 failed to read true");
            File.WriteAllText(file,"PASS 8 breed cursor themes (64 role renders) and dynamic 3D yarn, native hotspots, orientation, rolling pixels and transparency at 5 sizes, per-slot live updates, simulated restore and rollback."+Environment.NewLine+
                "PASS 6 new pets at 8 headings, 96 steps per walk/run cycle, rest, rolls, signature actions, grips, recoil, stun, 432 paw contacts, 288 moving tap traces, 300 chase frames per pet, paw contacts and tail lengths, 8 cats, breed-personality binding (7 pettable / 7 aloof) and persistence."+Environment.NewLine+
                "PASS modern Light/Dark tray menu hierarchy, 14 distinct pet mini-icons with trait/pettable badges, live status headers, grouped interaction counter, reset defaults and <=63-char tooltip safety."+Environment.NewLine+
                "PASS BongoCat Mver mode (all 14 breeds distinct, zero clipping, key dwell/hold/hop, mouse tracking/LMB/RMB/wheel, 50-tap sparkles, sleepy zZz, music beat notes, rectangular surface, 4 Bongo DSP audio waveforms)."+Environment.NewLine+
                "PASS topmost popup recovery and simulated session lock/unlock."+Environment.NewLine+
                "PASS "+frames+" chase frames, three menu sizes at two DPI levels, 8 breed-mapped personalities, 5 mood presets, custom validation, 27 procedural audio waveforms and settings persistence, negative monitor origin, no clipping, settled at corners, transparent window styles."+Environment.NewLine+motion.VerifyInput(file,render));
        }

        void VerifyBongo(string file)
        {
            // 1. State machine: key hold, dwell, rapid hop, mouse mapping, LMB/RMB/wheel, 50-tap sparkles, sleep & music.
            var bs=new BongoState();
            double now=1.0;
            if(!bs.OnKeyDown(0x41,0x1E,false,now)) throw new Exception("Bongo initial keydown should be fresh");
            if(bs.OnKeyDown(0x41,0x1E,false,now+0.01)) throw new Exception("Bongo held repeat should not double-count");
            if(bs.TapCount!=1 || bs.ActiveKeyIdx<0 || bs.HeldCount!=1) throw new Exception("Bongo keydown state mismatch");
            bs.OnKeyUp(0x41,0x1E,false,now+0.01);
            if(bs.HeldCount!=0 || bs.ActiveKeyIdx!=-1) throw new Exception("Bongo keyup did not clear hold");
            // Minimum 52ms slap dwell keeps paw visible even after <16ms tap.
            if(now+0.02>=bs.PawDwellUntil) throw new Exception("Bongo minimum slap dwell too short");
            bs.Step(now+0.02,0.016,false,0f);
            if(bs.PawDownAmt<0.25f) throw new Exception("Bongo paw did not slap down during dwell");
            // Rapid hop between keys.
            bs.OnKeyDown(0x44,0x20,false,now+=0.02);
            int capD=bs.ActiveKeyIdx;
            bs.OnKeyDown(0x4A,0x24,false,now+=0.01);
            int capJ=bs.ActiveKeyIdx;
            if(capD==capJ) throw new Exception("Bongo keys D and J collapsed to same cap");
            bs.OnKeyUp(0x4A,0x24,false,now+=0.01);
            if(bs.ActiveKeyIdx!=capD) throw new Exception("Bongo rapid hop did not return to still-held key");
            bs.ClearHeld();
            if(bs.HeldCount!=0 || bs.ActiveKeyIdx!=-1) throw new Exception("Bongo ClearHeld failed");
            // Mouse mapping, LMB/RMB, wheel.
            bs.OnMouseMove(new Point(100,100),new Rectangle(0,0,1000,1000),false);
            if(bs.MouseTargetU>0.3f || bs.MouseTargetV>0.3f) throw new Exception("Bongo mouse normalization failed");
            bs.OnMouseMove(new Point(100,100),new Rectangle(0,0,1000,1000),true);
            if(bs.MouseTargetU<0.7f) throw new Exception("Bongo mirrored mouse normalization failed");
            if(!bs.OnMouseDown("L",now+=0.05) || !bs.LmbDown) throw new Exception("Bongo LMB failed");
            bs.OnMouseUp("L");
            if(!bs.OnMouseDown("R",now+=0.05) || !bs.RmbDown) throw new Exception("Bongo RMB failed");
            bs.OnMouseUp("R");
            bs.OnWheel(-120,now+=0.05);
            if(bs.WheelGlow<0.9f) throw new Exception("Bongo wheel glow failed");
            // 50-tap celebration sparkle burst.
            while(bs.TapCount<50) {
                bs.OnKeyDown(0x20,0x39,false,now+=0.03);
                bs.OnKeyUp(0x20,0x39,false,now+=0.01);
            }
            bool anySparkle=false;
            for(int i=0;i<bs.Sparkles.Length;i++) if(bs.Sparkles[i].Active) anySparkle=true;
            if(!anySparkle) throw new Exception("Bongo 50-tap sparkle burst did not spawn");
            // Sleepy zZz after >8s idle.
            for(int i=0;i<220;i++) bs.Step(now+=0.05,0.05,false,0f);
            bool anyZ=false;
            for(int i=0;i<bs.Floaters.Length;i++) if(bs.Floaters[i].Active && !bs.Floaters[i].IsNote) anyZ=true;
            if(!anyZ) throw new Exception("Bongo sleepy zZz did not spawn after idle");
            // Music beat sync spawns note.
            bs.Step(now+=0.05,0.05,true,0.95f);
            bool anyNote=false;
            for(int i=0;i<bs.Floaters.Length;i++) if(bs.Floaters[i].Active && bs.Floaters[i].IsNote) anyNote=true;
            if(!anyNote) throw new Exception("Bongo music beat note did not spawn");
            bs.ResetCounter();
            if(bs.TapCount!=0) throw new Exception("Bongo ResetCounter failed");

            // 2. Rectangular SpriteSurface allocation & disposal check + taskbar exclusion check.
            using(var rectSurf=new SpriteSurface(392,208)) {
                if(rectSurf.Width!=392 || rectSurf.Height!=208 || rectSurf.Bytes!=392*208*4)
                    throw new Exception("Rectangular SpriteSurface dimensions mismatch");
            }
            var mon=new Rectangle(0,0,1920,1080);
            Rectangle sBot=SubtractTaskbar(mon,mon,new Rectangle(0,1032,1920,48));
            if(sBot.Bottom!=1032 || (sBot.Bottom-208)+208>1032) throw new Exception("Bottom taskbar subtraction failed");
            Rectangle sTop=SubtractTaskbar(mon,mon,new Rectangle(0,0,1920,40));
            if(sTop.Top!=40) throw new Exception("Top taskbar subtraction failed");
            Rectangle sLeft=SubtractTaskbar(mon,mon,new Rectangle(0,0,64,1080));
            if(sLeft.Left!=64) throw new Exception("Left taskbar subtraction failed");
            Rectangle sRight=SubtractTaskbar(mon,mon,new Rectangle(1856,0,64,1080));
            if(sRight.Right!=1856) throw new Exception("Right taskbar subtraction failed");
            Rectangle sWork=SubtractTaskbar(mon,new Rectangle(0,0,1920,1020),new Rectangle(0,1032,1920,48));
            if(sWork.Bottom!=1020) throw new Exception("Existing smaller work area was widened");
            // Native 1:1 Bongo surface width check (Medium 96 DPI baseline <= 200px).
            bool prevBongo=bongoMode; int prevSize=sizeIndex;
            bongoMode=true; ResizeSurface(1);
            int medW=frame.Width, medH=frame.Height;
            bongoMode=prevBongo; ResizeSurface(prevSize);
            if(medW>200 || medH>152) throw new Exception("Bongo native 1:1 surface unexpectedly oversized: "+medW+"x"+medH);

            // Render exact 1:1 native-size comparison sheet (Small / Medium / Large vs Follow Medium).
            using(var ns=new SKBitmap(780,260,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var ng=new SKCanvas(ns))
            using(var bg=new SKPaint { IsAntialias=true, Color=new SKColor(224,234,248) })
            using(var lbl=new SKPaint { IsAntialias=true, Color=new SKColor(35,38,48) })
            using(var tf=SKTypeface.FromFamilyName("Microsoft YaHei UI",SKFontStyle.Bold) ?? SKTypeface.Default)
            using(var fn=new SKFont(tf,12f)) {
                ng.Clear(new SKColor(244,241,236));
                var sampleM=new Motion(motion);
                sampleM.SetBreed("ragdoll");
                var sampleS=new BongoState();
                sampleS.TapCount=128;
                sampleS.OnKeyDown(0x47,0x22,false,2.0);
                sampleS.Step(2.04,0.04,false,0f);
                sampleM.PoseBongo(sampleS,2.04,0.04);
                string[] labels={"小 (0.72×)","中 (0.95×)","大 (1.25×)"};
                float xCur=18f;
                for(int idx=0;idx<3;idx++) {
                    float sc=PetScales[idx];
                    int bw=8*(int)Math.Ceiling(BongoState.LogicalW*sc/8.0);
                    int bh=8*(int)Math.Ceiling(BongoState.LogicalH*sc/8.0);
                    ng.DrawRoundRect(xCur,222-bh,bw,bh,6,6,bg);
                    ng.Save();
                    ng.Translate(xCur,222-bh);
                    bongoRender.Draw(ng,render,sampleM,sampleS,bw,bh,true,false,false);
                    ng.Restore();
                    ng.DrawText(labels[idx]+" "+bw+"×"+bh,xCur,244,SKTextAlign.Left,fn,lbl);
                    xCur+=bw+24f;
                }
                // Side-by-side Follow-mode Ragdoll at exact Medium (0.95×) scale for 1:1 head-size comparison!
                sampleM.bongoPoseActive=false;
                sampleM.Clip(0,0.2,0);
                ng.DrawRoundRect(xCur,222-140,140,140,6,6,bg);
                render.Draw(ng,sampleM,xCur+70,222-46,0.95f);
                ng.DrawText("跟随模式 中 (0.95×)",xCur,244,SKTextAlign.Left,fn,lbl);
                Save(ns,file+".bongo-1to1.png");
            }

            // 3. Render high-resolution 14-breed REAL-RIG BongoCat Mver contact sheet (2x7) over light/dark backdrops.
            const int tw=460,th=342,pad=16,cols=2,rows=7;
            int sw=cols*tw+(cols+1)*pad;
            int sh=rows*th+(rows+1)*pad;
            var hashes=new System.Collections.Generic.HashSet<int>();
            var bm=new Motion(motion);
            using(var sheet=new SKBitmap(sw,sh,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var g=new SKCanvas(sheet))
            using(var tile=new SKBitmap(tw,th,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var tc=new SKCanvas(tile))
            using(var bgLight=new SKPaint { IsAntialias=true, Color=new SKColor(224,234,248) })
            using(var bgDark=new SKPaint { IsAntialias=true, Color=new SKColor(34,37,54) })
            using(var labelBg=new SKPaint { IsAntialias=true, Color=new SKColor(20,22,30,175) })
            using(var labelFg=new SKPaint { IsAntialias=true, Color=SKColors.White })
            using(var tf=SKTypeface.FromFamilyName("Microsoft YaHei UI",SKFontStyle.Bold) ?? SKTypeface.Default)
            using(var font=new SKFont(tf,14f)) {
                g.Clear(new SKColor(244,241,236));
                for(int i=0;i<BreedSpec.All.Length;i++) {
                    BreedSpec b=BreedSpec.All[i];
                    int col=i%cols,row=i/cols;
                    float ox=pad+col*(tw+pad),oy=pad+row*(th+pad);
                    bool dark=(col==1);

                    var st=new BongoState();
                    double t=2.0;
                    st.TapCount=123+i*50;
                    st.LastActionTime=t;
                    st.OnMouseMove(new Point(220+(i*55)%560,260+(i*40)%460),new Rectangle(0,0,1000,1000),false);
                    bool music=false;
                    if(i%4==0) {
                        st.OnKeyDown((ushort)(0x41+(i%12)),0x1E,false,t);
                        st.Step(t+=0.04,0.04,false,0f);
                    } else if(i%4==1) {
                        st.OnMouseDown("L",t);
                        st.Step(t+=0.04,0.04,false,0f);
                    } else if(i%4==2) {
                        music=true;
                        st.Step(t+=0.05,0.05,true,0.92f);
                        st.SpawnMusicNote();
                        for(int s=0;s<10;s++) st.Step(t+=0.05,0.05,true,0.78f);
                    } else {
                        st.LastActionTime=t-10.0;
                        st.SpawnZzz();
                        for(int s=0;s<10;s++) st.Step(t+=0.05,0.05,false,0f);
                    }
                    if(b.Key=="ragdoll" || b.Key=="golden") {
                        for(int k=0;k<36;k++) {
                            st.OnKeyDown((ushort)(0x41+(k%10)),0x1E,false,t+k*0.02);
                            st.OnKeyUp((ushort)(0x41+(k%10)),0x1E,false,t+k*0.02+0.01);
                        }
                        st.OnKeyDown(0x47,0x22,false,t+0.8);
                        st.Step(t+0.84,0.04,false,0f);
                    }

                    bm.SetBreed(b.Key);
                    bm.PoseBongo(st,t,0.04);

                    tc.Clear(SKColors.Transparent);
                    bongoRender.Draw(tc,render,bm,st,tw,th,true,false,false);
                    for(int x=0;x<tw;x+=2) {
                        if(tile.GetPixel(x,0).Alpha>40)
                            throw new Exception("Bongo real-rig sprite clipped at top edge for breed: "+b.Key);
                    }
                    int h=17;
                    for(int py=40;py<230;py+=4) for(int px=120;px<340;px+=4) {
                        SKColor pxCol=tile.GetPixel(px,py);
                        if(pxCol.Alpha<180) continue;
                        h=unchecked(h*31+(pxCol.Red>>3)*1024+(pxCol.Green>>3)*32+(pxCol.Blue>>3));
                    }
                    hashes.Add(h);

                    g.DrawRoundRect(ox,oy,tw,th,14f,14f,dark?bgDark:bgLight);
                    g.DrawBitmap(tile,ox,oy);
                    string tag=b.Name+(music?" · 音乐":"");
                    g.DrawRoundRect(ox+10,oy+10,Math.Max(78,tag.Length*14+18),24,12,12,labelBg);
                    g.DrawText(tag,ox+20,oy+27,SKTextAlign.Left,font,labelFg);
                }
                if(hashes.Count!=BreedSpec.All.Length)
                    throw new Exception("Not all 14 breeds produced distinct Bongo renders: "+hashes.Count);
                Save(sheet,file+".bongo-breeds.png");
            }
        }

        void VerifyTrayMenu(string file,string coatTest,string sizeTest,string moodTest)
        {
            // 1. Verify all miniature pet icons render distinct non-empty bitmaps with clear corners.
            var iconHashes=new System.Collections.Generic.HashSet<int>();
            for(int i=0;i<BreedSpec.All.Length;i++) {
                BreedSpec b=BreedSpec.All[i];
                Bitmap ic=breedIcons.Get(b.Key,18);
                if(ic==null || ic.Width!=18 || ic.Height!=18)
                    throw new Exception("Breed mini-icon size mismatch: "+b.Key);
                if(ic.GetPixel(0,0).A>0 || ic.GetPixel(17,0).A>0)
                    throw new Exception("Breed mini-icon corner clipped: "+b.Key);
                int h=17,opaque=0;
                for(int py=2;py<16;py++) for(int px=2;px<16;px++) {
                    Color col=ic.GetPixel(px,py);
                    if(col.A<128) continue;
                    opaque++;
                    h=unchecked(h*31+(col.R>>3)*1024+(col.G>>3)*32+(col.B>>3));
                }
                if(opaque<40) throw new Exception("Breed mini-icon rendered blank: "+b.Key);
                iconHashes.Add(h);
            }
            if(iconHashes.Count!=BreedSpec.All.Length)
                throw new Exception("Not all breed mini-icons produced distinct renders");

            // 2. Verify tooltip length safety across every breed/mode/pause combination.
            foreach(BreedSpec b in BreedSpec.All) {
                PersonalityProfile p=Motion.FindPersonality(b.DefaultPersonality);
                foreach(bool ps in new[]{false,true}) foreach(bool bm in new[]{false,true}) {
                    string tip=FormatTrayTooltip(b.Name,p.Name,ps,bm);
                    if(tip.Length==0 || tip.Length>63)
                        throw new Exception("Tray tooltip out of 63-char NotifyIcon limit: "+tip);
                }
            }

            // 3. Build the live tray menu, verify compact hierarchy (no separate personality menu), dynamic labels, and Light/Dark preview.
            try {
                using(var menu=BuildTrayMenu(coatTest,sizeTest,moodTest,false)) {
                    if(menu.Items.Count!=17)
                        throw new Exception("Unexpected tray menu item count: "+menu.Items.Count);
                    if(statusHeaderMenu.Enabled || !statusHeaderMenu.Text.Contains("黑猫") || !statusHeaderMenu.Text.Contains("高冷"))
                        throw new Exception("Tray header initial state mismatch: "+statusHeaderMenu.Text);
                    if(interactMenu.Text!="互动玩法  ·  5/6")
                        throw new Exception("Interaction counter mismatch: "+interactMenu.Text);

                    for(int i=0;i<BreedSpec.All.Length;i++) {
                        if(BreedSpec.All[i].Kind==AnimalKind.Cat) continue;
                        breedMenu.DropDownItems[i].PerformClick();
                        if(meowMenu.Text!=motion.CallLabel || !petActions.Available ||
                           petActions.DropDownItems[0].Text!=motion.SignatureLabel)
                            throw new Exception("Species menu mismatch "+motion.BreedKey);
                    }

                    // Select Ragdoll (auto-maps to clingy & 可撸) + Large + Affectionate + turn off Controls/Music + turn on Play.
                    breedMenu.DropDownItems[4].PerformClick(); // ragdoll
                    sizeMenu.DropDownItems[2].PerformClick();  // 大
                    moodMenu.DropDownItems[3].PerformClick();  // 撒娇
                    controlsMenu.PerformClick();               // off -> 4/6
                    musicMenu.PerformClick();                  // off -> 3/6
                    play.PerformClick();                       // on -> 4/6
                    if(breedMenu.Text!="品种  ·  布偶猫" || sizeMenu.Text!="体型  ·  大" ||
                       moodMenu.Text!="心情  ·  撒娇" || interactMenu.Text!="互动玩法  ·  4/6" ||
                       !statusHeaderMenu.Text.Contains("可撸") || !motion.CanPet || motion.PersonalityKey!="clingy")
                        throw new Exception("Dynamic tray menu labels or breed-personality bind did not sync: "+statusHeaderMenu.Text+" / "+breedMenu.Text+" / "+motion.PersonalityKey);

                    // Render Light & Dark visual preview sheet with Ragdoll active and check Light vs Dark contrast.
                    using(var preview=BreedIconBank.RenderPreview(menu,breedMenu,menuRenderer)) {
                        Color lc=preview.GetPixel(24,24);
                        Color dc=preview.GetPixel(preview.Width/2+24,24);
                        int lLuma=(lc.R*299+lc.G*587+lc.B*114)/1000;
                        int dLuma=(dc.R*299+dc.G*587+dc.B*114)/1000;
                        if(lLuma<200 || dLuma>80)
                            throw new Exception("Light/Dark tray menu contrast check failed: light="+lLuma+", dark="+dLuma);
                        preview.Save(file+".tray-menu.png",System.Drawing.Imaging.ImageFormat.Png);
                    }

                    // Test Bongo mode switching & sync.
                    modeBongoItem.PerformClick();
                    if(!bongoMode || modeMenu.Text!="陪伴模式  ·  右下角 Bongo" || !statusHeaderMenu.Text.Contains("Bongo"))
                        throw new Exception("Bongo mode switch did not update tray menu: "+modeMenu.Text);
                    bongoMirrorItem.PerformClick();
                    if(!bongoMirror) throw new Exception("Bongo mirror toggle failed");
                    bongoCounterItem.PerformClick();
                    if(bongoCounter) throw new Exception("Bongo counter toggle failed");

                    // Test Pause/Resume & ApplyDefaultSettings.
                    pauseMenu.PerformClick();
                    if(!paused || pauseMenu.Text!="恢复猫咪" || meowMenu.Enabled || !statusHeaderMenu.Text.Contains("已暂停"))
                        throw new Exception("Pause toggle did not update tray menu state");
                    ApplyDefaultSettings(false);
                    if(paused || bongoMode || !bongoCounter || bongoMirror || bongoDragUnlocked || motion.BreedKey!="black" || sizeIndex!=1 || motion.PersonalityKey!="hunter" || motion.CanPet ||
                       motion.MoodMode!="auto" || !controlsEnabled || !perchEnabled || !musicEnabled || motion.AllowPlay || !meowMenu.Enabled ||
                       breedMenu.Text!="品种  ·  黑猫" || interactMenu.Text!="互动玩法  ·  5/6")
                        throw new Exception("ApplyDefaultSettings did not cleanly restore defaults");
                }
            } finally {
                statusHeaderMenu=pauseMenu=play=pointerMenu=soundMenu=tugMenu=perchMenu=iconsMenu=controlsMenu=musicMenu=autoStartMenu=meowMenu=petActions=modeMenu=modeFollowItem=modeBongoItem=bongoCounterItem=bongoMirrorItem=bongoDragItem=bongoSoundMenu=breedMenu=sizeMenu=moodMenu=interactMenu=null;
                bongoMode=false;
                bongoCounter=true;
                bongoMirror=false;
                bongoDragUnlocked=false;
                ResizeSurface(1);
                motion.SetBreed("black");
                motion.SetMood("auto");
                CursorHider.SetCoat("black");
                yarn.SetCoat("black");
                tugEnabled=perchEnabled=iconsEnabled=controlsEnabled=musicEnabled=true;
                motion.AllowPlay=false;
                paused=false;
            }
        }

        void IndependentPreview(string folder)
        {
            Directory.CreateDirectory(folder);
            var pets=Array.FindAll(BreedSpec.All,b=>b.Kind!=AnimalKind.Cat);
            var samples=new Motion[pets.Length];
            const int fps=30, frames=525;
            for(int n=0;n<pets.Length;n++) {
                var m=samples[n]=new Motion(42);
                m.SetBreed(pets[n].Key);
                m.Reset(); m.X=800; m.Y=600;
            }
            using(var frame=new SKBitmap(1080,640))
            using(var canvas=new SKCanvas(frame))
            using(var textPaint=new SKPaint {IsAntialias=true,Color=new SKColor(65,56,51)})
            using(var paper=new SKPaint {IsAntialias=true,Color=new SKColor(255,253,249)})
            using(var type=SKTypeface.FromFamilyName("Microsoft YaHei",SKFontStyle.Bold))
            using(var font=new SKFont(type,18)) {
                for(int i=0;i<frames;i++) {
                    canvas.Clear(new SKColor(239,234,226));
                    int scene=i/105;
                    string title=new[]{"专属动作","左右蹭脸 · 右侧示范","前爪拨球 · 低位与高位","双爪搬运","转身坐姿"}[scene];
                    canvas.DrawText(title,540,34,SKTextAlign.Center,font,textPaint);
                    for(int n=0;n<pets.Length;n++) {
                        var m=samples[n];
                        float x=180+360*(n%3),y=266+292*(n/3);
                        float shiftX=scene==3?-46:0,shiftY=-8;
                        canvas.DrawRoundRect(x-169,y-212,338,280,18,18,paper);
                        canvas.DrawText(pets[n].Name,x,y+47,SKTextAlign.Center,font,textPaint);
                        if(i%105==0) m.Reset();
                        Joint mark=m.PreviewIndependent(scene,(i%105)/(double)fps);
                        const float z=1.72f;
                        if(scene==4) canvas.DrawRoundRect(x-116,y-8,232,9,4,4,textPaint);
                        render.Draw(canvas,m,x+shiftX,y+shiftY,z);
                        if(scene==2 || scene==3) {
                            float tx=x+shiftX+z*mark.X,ty=y+shiftY+z*(.3746f*mark.Z-.927f*mark.Y);
                            textPaint.Color=new SKColor(197,103,53);
                            if(scene==2) {
                                if(Math.Abs(tx-x)<153) canvas.DrawCircle(tx,ty,13,textPaint);
                            } else {
                                canvas.DrawRoundRect(tx,ty-32,54,54,8,8,textPaint);
                                canvas.DrawRect(tx+23,ty-32,8,54,paper);
                            }
                            textPaint.Color=new SKColor(65,56,51);
                        }
                    }
                    Save(frame,Path.Combine(folder,i.ToString("D3")+".png"));
                }
            }
        }

        void SpeciesPreview(string folder)
        {
            Directory.CreateDirectory(folder);
            var pets=Array.FindAll(BreedSpec.All,b=>b.Kind!=AnimalKind.Cat);
            var samples=new Motion[pets.Length];
            const int fps=30, rate=22050, frames=720;
            var pcm=new short[rate*frames/fps];
            for(int n=0;n<pets.Length;n++) {
                var m=samples[n]=new Motion(42);
                m.SetBreed(pets[n].Key);
                m.Reset(); m.X=800; m.Y=600;
                float[] voice=SoundEngine.BuildAnimalCall(pets[n],false);
                int at=(n*30+5)*rate/fps;
                for(int i=0;i<voice.Length;i++) pcm[at+i]=(short)(voice[i]*27500);
            }
            using(var writer=new BinaryWriter(File.Create(Path.Combine(folder,"calls.pcm"))))
                foreach(short value in pcm) writer.Write(value);
            using(var frame=new SKBitmap(1080,640))
            using(var canvas=new SKCanvas(frame))
            using(var textPaint=new SKPaint {IsAntialias=true,Color=new SKColor(65,56,51)})
            using(var paper=new SKPaint {IsAntialias=true,Color=new SKColor(255,253,249)})
            using(var type=SKTypeface.FromFamilyName("Microsoft YaHei",SKFontStyle.Bold))
            using(var font=new SKFont(type,18)) {
                for(int i=0;i<frames;i++) {
                    canvas.Clear(new SKColor(239,234,226));
                    string title=i<180?"叫声与跺脚":i<270?"专属动作":i<420?"拖拽、换向与松手":i<540?"眩晕与恢复":i<600?"歪头与观察":i<660?"蓄力扑跳":"打哈欠与打盹";
                    canvas.DrawText(title,540,34,SKTextAlign.Center,font,textPaint);
                    for(int n=0;n<pets.Length;n++) {
                        var m=samples[n];
                        float x=180+360*(n%3),y=266+292*(n/3);
                        float shiftX=0,shiftY=i>=180 && i<270?-10:0;
                        canvas.DrawRoundRect(x-169,y-212,338,280,18,18,paper);
                        canvas.DrawText(pets[n].Name,x,y+47,SKTextAlign.Center,font,textPaint);
                        double time=i/(double)fps;
                        if(i<180) {
                            int local=i-n*30;
                            m.SampleAnimalAction(local>=0 && local<30?"meow":"sit",
                                local>=0 && local<30?local/29.0:(time%2)/2,time);
                        } else if(i<270) m.SampleAnimalAction("purr360",(i-180)/89.0,time);
                        else if(i<420) {
                            int f=i-270;
                            if(f==0) { m.Reset(); m.X=800; m.Y=600; }
                            int dx=f<38?f*3:f<80?114-5*(f-38):-96;
                            int dy=f<80?0:Math.Min(90,(f-80)*3);
                            var target=new Point(800+dx,610+dy);
                            if(f==0) m.Press("L",target,time,17);
                            if(f==104) m.Release(target,time);
                            m.Step(target,time,1.0/fps,1.44,new Rectangle(0,0,1600,1200),false);
                            shiftX=(float)(m.X-target.X)+dx*.12f;
                            shiftY=(float)(m.Y-target.Y)+dy*.18f-35;
                            if(f<104) {
                                float tx=x+dx*.12f,ty=y+dy*.18f-35;
                                textPaint.Color=new SKColor(198,104,60);
                                canvas.DrawRect(tx-2,ty-75,4,75,textPaint);
                                canvas.DrawRect(tx-66,ty-2,66,4,textPaint);
                                canvas.DrawCircle(tx,ty,7,textPaint);
                                textPaint.Color=new SKColor(65,56,51);
                            }
                        } else if(i<540) {
                            if(i==420) { m.Reset(); m.X=800; m.Y=600; }
                            m.PreviewDizzy((i-420)/(double)fps);
                        } else {
                            if(i==540) m.Reset();
                            string clip=i<600?(n%2==0?"tilt":"hunt"):i<660?"pounce":(n%2==0?"yawn":"dream");
                            m.SampleAnimalAction(clip,(i%60)/59.0,time);
                        }
                        render.Draw(canvas,m,x+shiftX,y+shiftY,1.44f);
                    }
                    Save(frame,Path.Combine(folder,i.ToString("D3")+".png"));
                }
            }
        }

        // Quarter-speed replay of the input queue at 120 Hz.
        void PawPreview(string folder)
        {
            Directory.CreateDirectory(folder);
            var pets=Array.FindAll(BreedSpec.All,b=>b.Kind!=AnimalKind.Cat);
            var samples=new Motion[pets.Length];
            var area=new Rectangle(0,0,1920,1080);
            const double dt=1.0/120;
            const float zoom=1.48f;
            string[] buttons={"L","R","M"};
            using(var frame=new SKBitmap(960,270*((pets.Length+2)/3)))
            using(var canvas=new SKCanvas(frame))
            using(var ring=new SKPaint { IsAntialias=true, Style=SKPaintStyle.Stroke, StrokeWidth=2 }) {
                for(int i=0;i<288;i++) {
                    canvas.Clear(new SKColor(245,241,234));
                    int phase=i%96, beat=i/96;
                    var target=new Point(960+(beat==0?50:beat==1?-50:22),540+(beat==2?26:10));
                    for(int slot=0;slot<pets.Length;slot++) {
                        if(i==0) {
                            samples[slot]=new Motion(42);
                            samples[slot].SetBreed(pets[slot].Key);
                            samples[slot].Reset();
                            samples[slot].X=960; samples[slot].Y=540;
                        }
                        var pet=samples[slot];
                        if(phase==24) pet.Press(buttons[beat],target,i*dt,0);
                        if(phase==39) pet.Release(target,i*dt);
                        pet.Step(target,(i+1)*dt,dt,zoom,area,false);
                        float ox=160+320*(slot%3),oy=164+270*(slot/3);
                        render.Draw(canvas,pet,ox+(float)(pet.X-960),oy+(float)(pet.Y-540),zoom);
                        ring.Color=phase>=24 && phase<39?new SKColor(215,83,48):new SKColor(56,112,126);
                        canvas.DrawCircle(ox+target.X-960,oy+target.Y-540,phase<24?7:5,ring);
                    }
                    Save(frame,Path.Combine(folder,i.ToString("D3")+".png"));
                }
            }
        }

        void AnimalPreview(string folder,bool actions=false)
        {
            Directory.CreateDirectory(folder);
            using(var frame=new SKBitmap(960,540))
            using(var canvas=new SKCanvas(frame)) {
                var sample=new Motion(42);
                for(int i=0;i<(actions?360:240);i++) {
                    canvas.Clear(new SKColor(245,241,234));
                    int slot=0;
                    foreach(var pet in BreedSpec.All) {
                        if(pet.Kind==AnimalKind.Cat) continue;
                        sample.SetBreed(pet.Key);
                        double time=i/30.0;
                        double stride=time*(pet.Kind==AnimalKind.Hamster?4:2);
                        if(actions) {
                            if(i<45) sample.SampleAnimalAction("lieDown",i/44.0,time);
                            else if(i<135) sample.SampleAnimalAction("sleepSide",(i-45)/89.0,time);
                            else if(i<225) sample.SampleAnimalAction("sleepBack",(i-135)/89.0,time);
                            else if(i<270) sample.SampleAnimalAction("wake",(i-225)/44.0,time);
                            else if(i<330) sample.SampleAnimalAction(pet.Kind==AnimalKind.Dog?"stretch":"wash",(i-270)/59.0,time);
                            else sample.SampleAnimalAction("roll",(i-330)/29.0,time);
                        } else if(i<60) {
                            sample.Clip(0,time/4,0);
                            sample.AnimalSeat(time/4);
                        } else {
                            double angle=i<120?.38:i<180?Math.PI/2:Math.PI*.33;
                            sample.Pose(time/4,stride,angle,1,i>=180?1:0);
                        }
                        render.Draw(canvas,sample,160+(slot%3)*320,194+(slot/3)*270,1.72f);
                        slot++;
                    }
                    Save(frame,Path.Combine(folder,i.ToString("D3")+".png"));
                }
            }
        }

        void VerifyAnimalClips(string file)
        {
            var sample=new Motion(42);
            int rows=Array.FindAll(BreedSpec.All,b=>b.Kind!=AnimalKind.Cat).Length;
            using(var sheet=new SKBitmap(5*192,rows*154))
            using(var canvas=new SKCanvas(sheet))
            using(var tile=new SKBitmap(192,154))
            using(var c=new SKCanvas(tile)) {
                canvas.Clear(new SKColor(244,240,232));
                int row=0;
                foreach(var pet in BreedSpec.All) {
                    if(pet.Kind==AnimalKind.Cat) continue;
                    sample.SetBreed(pet.Key);
                    sample.VerifyAnimalGait();
                    var chase=new Motion(42);
                    chase.SetBreed(pet.Key);
                    chase.VerifyIndependentMotion();
                    chase.VerifyAnimalActions();
                    chase.VerifyAnimalChase();
                    chase.VerifyAnimalStrikes();
                    chase.VerifyAnimalInteractions();
                    for(int col=0;col<5;col++) {
                        int clip=(col+1)/2;
                        sample.Clip(clip,col%2==0?.75:.25,col==0?.32:Math.PI/2);
                        Joint expression;
                        Joint[] pose=sample.FacePose(out expression);
                        for(int n=0;n<pose.Length;n++)
                            if(!(pose[n].Length<200)) throw new Exception("Invalid pose "+pet.Key);
                        for(int k=29;k<=40;k++)
                            if(Math.Abs((pose[k]-pose[k-1]).Length-pet.TailLength/12)>.01f)
                                throw new Exception("Invalid tail length "+pet.Key);
                        for(int leg=11;leg<28;leg+=5)
                            if((pose[leg]-sample.J[leg]).Length>.001f)
                                throw new Exception("Foot drift "+pet.Key);
                        if(clip!=0) {
                            Joint foot=pose[11],head=pose[4];
                            sample.Clip(clip,col%2==0?.25:.75,Math.PI/2);
                            pose=sample.FacePose(out expression);
                            if((pose[11]-foot).Length+(pose[4]-head).Length<1)
                                throw new Exception("Static gait "+pet.Key);
                        }
                        c.Clear(SKColors.Transparent);
                        render.Draw(c,sample,96,113,1.03f);
                        for(int i=0;i<192;i++)
                            if(tile.GetPixel(i,0).Alpha!=0 || tile.GetPixel(i,153).Alpha!=0 ||
                               (i<154 && (tile.GetPixel(0,i).Alpha!=0 || tile.GetPixel(191,i).Alpha!=0)))
                                throw new Exception("Clipped gait "+pet.Key);
                        canvas.DrawBitmap(tile,col*192,row*154);
                    }
                    row++;
                }
                Save(sheet,file+".animal-clips.png");
            }
        }

        void VerifyBreeds(string file,string coatTest,Rectangle bounds)
        {
            // 1. Verify breed menu persistence, 1:1 breed-to-personality & pettable binding, and fallback.
            motion.SetBreed("black");
            motion.SetMood("auto");
            CursorHider.SetCoat("black");
            using(var bMenu=BreedMenu(coatTest)) {
                if(bMenu.DropDownItems.Count!=BreedSpec.All.Length ||
                   !((ToolStripMenuItem)bMenu.DropDownItems[0]).Checked)
                    throw new Exception("Default breed menu mismatch");
                int pettableCount=0;
                for(int i=0;i<BreedSpec.All.Length;i++) {
                    if(i>0) bMenu.DropDownItems[i].PerformClick();
                    BreedSpec b=BreedSpec.All[i];
                    if(motion.BreedKey!=b.Key || (i>0 && SavedCoat(coatTest)!=b.Key) || CursorHider.Coat!=b.Key)
                        throw new Exception("Breed selection did not update coat/cursor: "+b.Key);
                    if(motion.PersonalityKey!=b.DefaultPersonality)
                        throw new Exception("Breed switch did not strictly bind mapped personality: "+b.Key);
                    bool wantPettable=b.Key=="orange" || b.Key=="british" || b.Key=="siamese" || b.Key=="ragdoll" ||
                        b.Key=="pug" || b.Key=="golden" || b.Key=="hamster";
                    if(motion.CanPet!=wantPettable)
                        throw new Exception("Breed pettable flag mismatch: "+b.Key);
                    if(motion.CanPet) pettableCount++;
                    string itemText=((ToolStripMenuItem)bMenu.DropDownItems[i]).Text;
                    if(!itemText.Contains(wantPettable?"可撸":"躲手"))
                        throw new Exception("Breed menu item missing 可撸/躲手 badge: "+itemText);
                }
                if(pettableCount!=7) throw new Exception("Expected 7 pettable breeds, got "+pettableCount);
                bMenu.DropDownItems[0].PerformClick();
                if(motion.BreedKey!="black" || motion.PersonalityKey!="hunter" || motion.CanPet)
                    throw new Exception("Switching back to Black did not restore aloof hunter");
                File.WriteAllText(coatTest,"unknown_breed");
                if(SavedCoat(coatTest)!="black")
                    throw new Exception("Invalid coat file did not fall back to black");
            }

            // 2. Render pet showcase sheet (each with front idle + side walk) and verify distinct coats.
            var coatHashes=new System.Collections.Generic.HashSet<int>();
            using(var sheet=new SKBitmap(1280,16+282*((BreedSpec.All.Length+3)/4),SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var g=new SKCanvas(sheet))
            using(var tile=new SKBitmap(300,270,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var c=new SKCanvas(tile))
            using(var cardBg=new SKPaint { IsAntialias=true, Color=new SKColor(238,233,225) }) {
                g.Clear(new SKColor(248,246,242));
                var sample=new Motion();
                for(int i=0;i<BreedSpec.All.Length;i++) {
                    BreedSpec b=BreedSpec.All[i];
                    sample.SetBreed(b.Key);
                    int col=i%4, row=i/4;
                    float ox=16+col*316, oy=16+row*282;
                    g.DrawRoundRect(ox,oy,300,270,18,18,cardBg);

                    c.Clear(SKColors.Transparent);
                    sample.Clip(0,0,0);
                    render.Draw(c,sample,65,182,1.42f);
                    sample.Clip(1,.25,Math.PI/2);
                    render.Draw(c,sample,203,189,1.12f);

                    int h=17, opaque=0;
                    for(int py=40;py<240;py+=3) for(int px=30;px<270;px+=3) {
                        SKColor pxCol=tile.GetPixel(px,py);
                        if(pxCol.Alpha<180) continue;
                        opaque++;
                        h=unchecked(h*31+(pxCol.Red>>3)*1024+(pxCol.Green>>3)*32+(pxCol.Blue>>3));
                    }
                    if(opaque<180) throw new Exception("Breed rendered blank: "+b.Key);
                    coatHashes.Add(h);
                    g.DrawBitmap(tile,ox,oy);
                }
                if(coatHashes.Count!=BreedSpec.All.Length)
                    throw new Exception("Not all breeds produced distinct coat renders");
                Save(sheet,file+".breeds.png");
            }

            VerifyAnimalClips(file);

            // 3. Render packing boxes (Carry + Unpack) with each cat breed and verify distinct parcels.
            var parcelHashes=new System.Collections.Generic.HashSet<int>();
            var area=new Rectangle(0,0,2560,1440);
            double dt=1.0/60;
            using(var sheet=new SKBitmap(1200,16+236*((BreedSpec.All.Length+1)/2),SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var g=new SKCanvas(sheet))
            using(var tile=new SKBitmap(280,224,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var c=new SKCanvas(tile))
            using(var cardBg=new SKPaint { IsAntialias=true, Color=new SKColor(236,230,221) }) {
                g.Clear(new SKColor(248,246,242));
                var sample=new Motion();
                for(int i=0;i<BreedSpec.All.Length;i++) {
                    BreedSpec b=BreedSpec.All[i];
                    sample.SetBreed(b.Key);
                    int col=i%2, row=i/2;
                    float ox=14+col*592, oy=12+row*236;
                    g.DrawRoundRect(ox,oy,578,224,16,16,cardBg);

                    sample.Reset(); sample.X=740; sample.Y=600;
                    double now=0;
                    Point pt=new Point(800,600);
                    sample.Step(pt,now+=dt,dt,1,area,false);
                    var info=new IconHitInfo { Hit=true, IconRect=new Rectangle(776,576,48,48) };
                    sample.Press("L",pt,now,0,info);
                    for(int s=1;s<=22;s++) {
                        pt.X+=5;
                        sample.Step(pt,now+=dt,dt,1,area,false);
                    }
                    // Left half of breed card: Sealed parcel being carried by this cat breed.
                    c.Clear(SKColors.Transparent);
                    render.Draw(c,sample,122,152,1.28f);
                    int ph=17;
                    for(int py=60;py<200;py+=2) for(int px=145;px<265;px+=2) {
                        SKColor pxCol=tile.GetPixel(px,py);
                        if(pxCol.Alpha<180) continue;
                        ph=unchecked(ph*31+(pxCol.Red>>3)*1024+(pxCol.Green>>3)*32+(pxCol.Blue>>3));
                    }
                    if(b.Kind==AnimalKind.Cat) parcelHashes.Add(ph);
                    g.DrawBitmap(tile,ox+8,oy);

                    // Right half of breed card: Unpacking open flaps + glow + breed-colored sparkles.
                    sample.Release(pt,now);
                    for(int s=1;s<=12;s++) sample.Step(pt,now+=dt,dt,1,area,false);
                    c.Clear(SKColors.Transparent);
                    render.Draw(c,sample,114,154,1.28f);
                    g.DrawBitmap(tile,ox+292,oy);
                }
                if(parcelHashes.Count!=CatCursor.Breeds.Length)
                    throw new Exception("Not all breeds produced distinct packing boxes");
                Save(sheet,file+".breed-parcels.png");
            }

            // Restore default black cat baseline before remaining verification suites.
            motion.SetBreed("black");
            motion.ConfigurePersonality("hunter","auto");
            CursorHider.SetCoat("black");
        }

        int VerifyScale(Rectangle bounds,float scale)
        {
            int frames=0;
            motion.Reset();
            motion.X=-640;motion.Y=400;
            foreach(Point destination in new[]{new Point(-1100,100),new Point(-1,0),new Point(-1280,799),new Point(-670,390)}) {
                for(int i=0;i<240;i++) {
                    motion.Follow(destination.X,destination.Y,1.0/60,scale,bounds);
                    if(!bounds.Contains((int)motion.X,(int)motion.Y)) throw new Exception("Outside bounds");
                    PaintFrame(scale);
                    for(int k=0;k<Side;k+=4)
                        if(frame.GetPixel(k,0).Alpha>0 || frame.GetPixel(k,Side-1).Alpha>0 ||
                           frame.GetPixel(0,k).Alpha>0 || frame.GetPixel(Side-1,k).Alpha>0)
                            throw new Exception("Clipped sprite");
                    frames++;
                }
                if(!motion.Resting) throw new Exception("Cat kept moving at edge");
            }
            // Top-edge strike must never clip the cat's body/ears above the monitor top.
            motion.Reset();
            motion.X=bounds.Left+640; motion.Y=bounds.Top+92*scale;
            Point topClick=new Point(bounds.Left+640,bounds.Top+2);
            motion.Step(topClick,0,1.0/60,scale,bounds,false);
            motion.Press("L",topClick,0,0);
            for(int i=1;i<=30;i++) {
                motion.Step(topClick,i/60.0,1.0/60,scale,bounds,false);
                if(motion.Y<bounds.Top+92*scale-.01) throw new Exception("Top-edge strike left monitor bounds");
                if(i==6 || i==7) {
                    PaintFrame(scale,bounds);
                    int clipRows=bounds.Top-((int)Math.Round(motion.Y)-Side/2);
                    for(int row=0;row<Math.Min(Side,clipRows);row++)
                        for(int col=0;col<Side;col+=2)
                            if(frame.GetPixel(col,row).Alpha>128 && render.OnBody(col,row))
                                throw new Exception("Top-edge strike clipped cat body above monitor top at scale "+scale);
                }
            }
            return frames;
        }

        // Render and submit the same 320px surface as the live app. Leave the
        // window hidden for unattended measurements; do not move the cursor.
        void Benchmark(string file,int rounds)
        {
            var area=Screen.PrimaryScreen.Bounds;
            var proc=Process.GetCurrentProcess();
            var handle=Handle;
            int submitted=0;
            using(var log=new StreamWriter(file)) {
                log.AutoFlush=true;
                log.WriteLine("mode,seconds,frames,fps,cpu_one_core_pct,cpu_machine_pct,private_MiB,working_MiB,frame_p95_ms,presented,draw_mean_ms,present_mean_ms,gen0");
                for(int k=-1;k<3*rounds;k++) {
                    int kind=Math.Max(k,0)%3;
                    double[] costs=new double[1024];
                    int count=0;
                    submitted=0;
                    proc.Refresh();
                    double start=timer.Elapsed.TotalSeconds, deadline=start, draw=0,present=0;
                    var cpu=proc.TotalProcessorTime;
                    while(timer.Elapsed.TotalSeconds-start<(k<0?2:6)) {
                        Application.DoEvents();
                        double now=timer.Elapsed.TotalSeconds;
                        if(now<deadline) { Thread.Sleep(Math.Max(1,(int)((deadline-now)*1000))); continue; }
                        motion.Clip(kind,(now-start)/(kind==0?4:kind==1?.72:.44),kind==0?0:Math.PI/2);
                        PaintFrame(.95f);
                        double drawn=timer.Elapsed.TotalSeconds;
                        draw+=drawn-now;
                        if(sprite.Present(handle,frame.GetPixels(),area,100+count%300,100)) submitted++;
                        present+=timer.Elapsed.TotalSeconds-drawn;
                        costs[count++]=(timer.Elapsed.TotalSeconds-now)*1000;
                        deadline+=1.0/(kind==0?24:60);
                    }
                    double elapsed=timer.Elapsed.TotalSeconds-start;
                    proc.Refresh();
                    double use=(proc.TotalProcessorTime-cpu).TotalSeconds/elapsed*100;
                    Array.Sort(costs,0,count);
                    log.WriteLine(string.Format(CultureInfo.InvariantCulture,
                        "{0},{1:F2},{2},{3:F1},{4:F2},{5:F3},{6:F1},{7:F1},{8:F3},{9},{10:F3},{11:F3},{12}",
                        k<0?"warmup":kind==0?"idle":kind==1?"walk":"run",elapsed,count,count/elapsed,use,
                        use/Environment.ProcessorCount,proc.PrivateMemorySize64/1048576.0,
                        proc.WorkingSet64/1048576.0,costs[(int)(count*.95)],submitted,draw*1000/count,
                        present*1000/count,GC.CollectionCount(0)));
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if(disposing && !IsDisposed) {
                sound.Dispose();
                yarn.Dispose();
                breedIcons.Dispose();
                if(menuFont!=null) { menuFont.Dispose(); menuFont=null; }
                if(menuBoldFont!=null) { menuBoldFont.Dispose(); menuBoldFont=null; }
                CursorHider.Show();
                if(tray!=null) { tray.Visible=false; tray.Icon.Dispose(); tray.ContextMenuStrip.Dispose(); tray.Dispose(); }
                if(bongoCountDirty) SaveBongoCount();
                canvas.Dispose(); frame.Dispose(); sprite.Dispose(); render.Dispose(); bongoRender.Dispose();
            }
            base.Dispose(disposing);
        }

        [STAThread]
        internal static int Main(string[] args)
        {
            bool interactive=args.Length!=2;
            Mutex singleInstance=null;
            try {
                if(interactive) {
                    bool created;
                    singleInstance=new Mutex(true,"CatNative single instance",out created);
                    if(!created) return 0;
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                    Application.ThreadException+=delegate { try { CursorHider.Show(); } catch {} };
                    AppDomain.CurrentDomain.UnhandledException+=delegate { try { CursorHider.Show(); } catch {} };
                    AppDomain.CurrentDomain.ProcessExit+=delegate { try { CursorHider.Show(); } catch {} };
                }
                try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch(EntryPointNotFoundException) {}
                Application.EnableVisualStyles();
                if(args.Length==2 && (args[0]=="--sheet" || args[0]=="--sequence")) {
                    Export(args[1],args[0]=="--sequence");
                    return 0;
                }
                using(var app=new Prototype(args.Length==2 && args[0]=="--verify")) {
                    timeBeginPeriod(1);
                    try {
                        if(args.Length==2 && args[0]=="--benchmark") app.Benchmark(args[1],1);
                        else if(args.Length==2 && args[0]=="--benchmark-tabby") { app.motion.SetBreed("orange"); app.Benchmark(args[1],1); }
                        else if(args.Length==2 && args[0]=="--independent-preview") app.IndependentPreview(args[1]);
                        else if(args.Length==2 && args[0]=="--species-preview") app.SpeciesPreview(args[1]);
                        else if(args.Length==2 && args[0]=="--paw-preview") app.PawPreview(args[1]);
                        else if(args.Length==2 && args[0]=="--animal-actions") app.AnimalPreview(args[1],true);
                        else if(args.Length==2 && args[0]=="--animal-preview") app.AnimalPreview(args[1]);
                        else if(args.Length==2 && args[0]=="--verify") app.Verify(args[1]);
                        else if(args.Length==2 && args[0]=="--soak") app.Benchmark(args[1],5);
                        else app.RunPet();
                    } finally { timeEndPeriod(1); }
                }
                return 0;
            } catch(Exception error) {
                try { CursorHider.Show(); } catch {}
                if(args.Length==2) File.WriteAllText(args[1]+".error.txt",error.ToString());
                else MessageBox.Show(error.Message,"CatNative");
                return 1;
            } finally {
                if(singleInstance!=null) singleInstance.Dispose();
            }
        }
    }
}
