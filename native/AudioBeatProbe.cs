using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace CatCursorLite
{
    // Read-only Windows Core Audio output peak meter (IAudioMeterInformation).
    // - Zero microphone access, zero audio capture/recording: reads only the scalar 0..1 render peak.
    // - Polls on a low-priority background MTA thread (~45 Hz when active; sleeps when disabled/paused).
    // - Automatically recovers on audio device hot-plug / headless / no-sound-card environments.
    sealed class AudioBeatProbe : IDisposable
    {
        static readonly Guid ClsidDeviceEnumerator = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
        static readonly Guid IidAudioMeterInformation = new Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064");

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IntPtr ppDevices);
            [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams,
                [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        }

        [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioMeterInformation
        {
            [PreserveSig] int GetPeakValue(out float pfPeak);
        }

        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly Thread worker;
        volatile bool disposed, enabled;
        volatile float latestPeak;
        long suppressUntilTicks;

        public AudioBeatProbe()
        {
            worker = new Thread(PollLoop) {
                IsBackground = true,
                Name = "CatNative.AudioBeatProbe",
                Priority = ThreadPriority.BelowNormal
            };
            worker.SetApartmentState(ApartmentState.MTA);
            worker.Start();
        }

        public bool Enabled
        {
            get { return enabled; }
            set
            {
                if (enabled == value) return;
                enabled = value;
                if (!value) latestPeak = 0f;
                try { wake.Set(); } catch { }
            }
        }

        // Briefly ignore peaks triggered by our own cat vocalizations (meow/swat/trill) so the cat
        // never dances to its own sound effects.
        public void SuppressSelf(double seconds)
        {
            long until = clock.ElapsedTicks + (long)(seconds * Stopwatch.Frequency);
            long cur = Interlocked.Read(ref suppressUntilTicks);
            if (until > cur) Interlocked.Exchange(ref suppressUntilTicks, until);
        }

        public float Peak
        {
            get
            {
                if (!enabled || disposed) return 0f;
                if (clock.ElapsedTicks < Interlocked.Read(ref suppressUntilTicks)) return 0f;
                return latestPeak;
            }
        }

        static void SafeRelease(ref object obj)
        {
            if (obj != null) {
                try { Marshal.ReleaseComObject(obj); } catch { }
                obj = null;
            }
        }

        static void SafeRelease<T>(ref T obj) where T : class
        {
            if (obj != null) {
                try { Marshal.ReleaseComObject(obj); } catch { }
                obj = null;
            }
        }

        void PollLoop()
        {
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            IAudioMeterInformation meter = null;
            double lastRefresh = -10, nextRetry = 0;

            try {
                while (!disposed) {
                    if (!enabled) {
                        latestPeak = 0f;
                        SafeRelease(ref meter);
                        SafeRelease(ref device);
                        wake.WaitOne(400);
                        continue;
                    }

                    double now = clock.Elapsed.TotalSeconds;
                    if (meter == null) {
                        if (now < nextRetry) {
                            latestPeak = 0f;
                            wake.WaitOne(250);
                            continue;
                        }
                        if (!TryAcquireMeter(ref enumerator, ref device, ref meter)) {
                            latestPeak = 0f;
                            nextRetry = now + 3.0;
                            wake.WaitOne(400);
                            continue;
                        }
                        lastRefresh = now;
                    }

                    float p = 0f;
                    int hr = -1;
                    try { hr = meter.GetPeakValue(out p); } catch { hr = -1; }
                    if (hr != 0) {
                        latestPeak = 0f;
                        SafeRelease(ref meter);
                        SafeRelease(ref device);
                        nextRetry = now + 1.5;
                        wake.WaitOne(200);
                        continue;
                    }

                    if (float.IsNaN(p) || float.IsInfinity(p) || p < 0f) p = 0f;
                    else if (p > 1f) p = 1f;
                    latestPeak = p;

                    // Periodically re-bind default endpoint when silent so switching headphones/speakers
                    // mid-session automatically follows the newly active render device.
                    if (p < .002f && now - lastRefresh >= 5.0) {
                        SafeRelease(ref meter);
                        SafeRelease(ref device);
                        lastRefresh = now;
                    }

                    wake.WaitOne(22);
                }
            } finally {
                SafeRelease(ref meter);
                SafeRelease(ref device);
                SafeRelease(ref enumerator);
            }
        }

        static bool TryAcquireMeter(ref IMMDeviceEnumerator enumerator, ref IMMDevice device, ref IAudioMeterInformation meter)
        {
            SafeRelease(ref meter);
            SafeRelease(ref device);
            try {
                if (enumerator == null) {
                    Type t = Type.GetTypeFromCLSID(ClsidDeviceEnumerator);
                    if (t == null) return false;
                    enumerator = Activator.CreateInstance(t) as IMMDeviceEnumerator;
                    if (enumerator == null) return false;
                }
                // eRender = 0, eMultimedia = 1
                if (enumerator.GetDefaultAudioEndpoint(0, 1, out device) != 0 || device == null) {
                    SafeRelease(ref device);
                    return false;
                }
                Guid iid = IidAudioMeterInformation;
                object raw;
                // CLSCTX_ALL = 23
                if (device.Activate(ref iid, 23, IntPtr.Zero, out raw) != 0 || raw == null) {
                    SafeRelease(ref device);
                    return false;
                }
                meter = raw as IAudioMeterInformation;
                if (meter == null) {
                    SafeRelease(ref raw);
                    SafeRelease(ref device);
                    return false;
                }
                return true;
            } catch {
                SafeRelease(ref meter);
                SafeRelease(ref device);
                SafeRelease(ref enumerator);
                return false;
            }
        }

        public void Dispose()
        {
            disposed = true;
            enabled = false;
            latestPeak = 0f;
            try { wake.Set(); } catch { }
            try { if (worker != null && worker.IsAlive) worker.Join(300); } catch { }
            try { wake.Dispose(); } catch { }
        }
    }

    // Pure, unit-testable musical beat & groove detector + vibing cat presentation motion.
    sealed partial class Motion
    {
        float musicInputPeak;
        double musicFast, musicSlow, musicActiveTime, musicQuietTime;
        double musicEnergy, musicBeatPulse, musicPhase, musicBeatPeriod = .52, musicSinceBeat = 1.0;
        double musicNotePhase;
        int musicBeatCount;

        public float MusicEnergy { get { return (float)musicEnergy; } }
        public bool MusicListening { get { return musicActiveTime >= .55 || musicEnergy > .08; } }
        public float MusicBeatPulse { get { return (float)musicBeatPulse; } }
        public float MusicPhase { get { return (float)musicPhase; } }
        public float MusicNotePhase { get { return (float)musicNotePhase; } }
        public int MusicBeatCount { get { return musicBeatCount; } }

        public void SetAudioPeak(float peak)
        {
            if (float.IsNaN(peak) || float.IsInfinity(peak) || peak < 0f) peak = 0f;
            else if (peak > 1f) peak = 1f;
            musicInputPeak = peak;
        }

        void ClearMusicRhythm()
        {
            musicInputPeak = 0f;
            musicFast = musicSlow = musicActiveTime = musicQuietTime = 0;
            musicEnergy = musicBeatPulse = musicPhase = musicNotePhase = 0;
            musicBeatPeriod = .52;
            musicSinceBeat = 1.0;
            musicBeatCount = 0;
        }

        void UpdateMusicRhythm(double dt)
        {
            double subDt = Math.Min(.033, Math.Max(.001, dt));
            double peak = musicInputPeak;

            // Fast/slow loudness envelopes separate drum/bass transients from background level.
            double fastTau = peak > musicFast ? .022 : .11;
            double slowTau = peak < .012 ? .18 : .45;
            musicFast += (peak - musicFast) * (1 - Math.Exp(-subDt / fastTau));
            musicSlow += (peak - musicSlow) * (1 - Math.Exp(-subDt / slowTau));
            double flux = Math.Max(0, musicFast - musicSlow * 1.06);

            bool audible = musicSlow > .024 || musicFast > .040;
            if (audible) {
                musicActiveTime = Math.Min(4.0, musicActiveTime + subDt);
                musicQuietTime = 0;
            } else {
                musicQuietTime += subDt;
                musicActiveTime = Math.Max(0, musicActiveTime - subDt * 2.6);
            }

            // Require sustained audio (>= 0.55s) so short OS notification dings or clicks never trigger dancing.
            bool eligible = !Stunned && !Pulling && !iconDrag && iconTumble <= 0 &&
                rolling <= 0 && dodging <= 0 && !striking && !petActive && !Sleeping &&
                activeControl != ControlKind.Button && activeControl != ControlKind.Slider &&
                (!Living || activity == Activity.Sit || activity == Activity.Watch);

            double moveDamp = 1.0 - Smooth((moveWeight - .18) / .45);
            double sustained = Smooth((musicActiveTime - .55) / .45);
            double loudScale = Smooth((Math.Max(musicSlow, musicFast * .7) - .022) / .18);
            double targetEnergy = (eligible && musicQuietTime < .25)
                ? sustained * (.35 + .65 * loudScale) * moveDamp
                : 0;
            double eTau = targetEnergy > musicEnergy ? .22 : .20;
            musicEnergy += (targetEnergy - musicEnergy) * (1 - Math.Exp(-subDt / eTau));
            if (musicEnergy < .004 && targetEnergy == 0) musicEnergy = 0;

            musicSinceBeat += subDt;
            double onsetThresh = Math.Max(.032, musicSlow * .15);
            if (audible && flux > onsetThresh && musicSinceBeat >= .24) {
                if (musicSinceBeat >= .28 && musicSinceBeat <= 1.05) {
                    musicBeatPeriod += (musicSinceBeat - musicBeatPeriod) * .28;
                    musicBeatPeriod = ClampD(musicBeatPeriod, .32, .88);
                }
                musicSinceBeat = 0;
                musicBeatPulse = Math.Min(1.0, .65 + flux * 2.2);
                if (musicEnergy > .15) musicBeatCount++;
            } else {
                musicBeatPulse *= Math.Exp(-subDt / .12);
                if (musicBeatPulse < .003) musicBeatPulse = 0;
            }

            if (musicEnergy > .01) {
                // Continuous tempo-adaptive groove phase (alternates head tilt left/right on beats).
                musicPhase += subDt * Math.PI / Math.Max(.32, musicBeatPeriod);
                if (musicPhase > Math.PI * 200) musicPhase -= Math.PI * 200;
                musicNotePhase += subDt * (.95 + .45 * musicEnergy);
                if (musicNotePhase > 1000) musicNotePhase -= 1000;
            }
        }

        // Overlay rhythmic head bobbing, alternating beat tilt, and ear pops strictly on displayed[].
        // Preserves planted feet, ear root separation/lengths, and exact tail bone lengths.
        void ApplyMusicRhythmPose(float mask, ref Joint expression)
        {
            if (musicEnergy < .015 || petLevel > .15 || headShakeAge >= 0) return;
            float mw = (float)Smooth(musicEnergy) * mask;
            if (mw <= .01f) return;

            float beat = (float)musicBeatPulse * mw;
            float groove = (float)Math.Sin(musicPhase);
            float bounce = (float)(Math.Sin(musicPhase) * Math.Sin(musicPhase));

            // Crisp head nod on beat + soft chest bounce (leaving planted paws 100% locked!).
            float dyHead = -(2.3f * beat + .95f * bounce * mw);
            float dyNeck = dyHead * .72f;
            float dyChest = -(0.85f * beat + .35f * bounce * mw);
            displayed[2].Y += dyChest;
            displayed[3].Y += dyNeck;
            displayed[4].Y += dyHead;
            for (int n = 0; n < 2; n++) {
                int k = 8 + n * 5;
                displayed[k].Y += dyChest;
                displayed[k + 1].Y += dyChest * .42f;
            }

            // Alternating left-right vibing head tilt around gaze axis (rigid orthogonal skull frame!).
            float roll = groove * .155f * mw;
            float rc = (float)Math.Cos(roll), rs = (float)Math.Sin(roll);
            Joint h5 = displayed[5], h6 = displayed[6];
            displayed[5] = h5 * rc + h6 * rs;
            displayed[6] = h6 * rc - h5 * rs;

            // Crisp beat ear bounce around fixed ear roots.
            float earPop = beat * .19f * breed.EarLiveliness;
            displayed[EarStart].X += earPop;
            displayed[EarStart + 1].X += earPop;
            displayed[EarStart].Y += earPop * .45f + Math.Max(0, groove) * .08f * mw;
            displayed[EarStart + 1].Y += earPop * .45f + Math.Max(0, -groove) * .08f * mw;

            // Content subtle vibing smile.
            expression.X = Math.Max(expression.X, .28f * mw);
        }
    }
}
