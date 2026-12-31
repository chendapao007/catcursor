// Lightweight native procedural audio synthesizer (meow, paw swat, sleeping purr,
// tug grunt and release boing) via Win32 winmm waveOut. Zero external audio files,
// lazily opens the audio device only while playing, and degrades silently if no
// audio output device is present.
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace CatCursorLite
{
    sealed class SoundEngine : IDisposable
    {
        const int SampleRate = 22050;
        const int ChunkSamples = 1024;
        const int ChunkCount = 3;
        const uint CALLBACK_EVENT = 0x00050000;
        const uint WHDR_DONE = 0x00000001;
        const uint WAVE_MAPPER = 0xFFFFFFFF;

        [StructLayout(LayoutKind.Sequential)]
        struct WAVEFORMATEX
        {
            public ushort wFormatTag, nChannels;
            public uint nSamplesPerSec, nAvgBytesPerSec;
            public ushort nBlockAlign, wBitsPerSample, cbSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct WAVEHDR
        {
            public IntPtr lpData;
            public uint dwBufferLength, dwBytesRecorded;
            public IntPtr dwUser;
            public uint dwFlags, dwLoops;
            public IntPtr lpNext, reserved;
        }

        [DllImport("winmm.dll")]
        static extern uint waveOutOpen(out IntPtr phwo, uint uDeviceID, ref WAVEFORMATEX pwfx,
            IntPtr dwCallback, IntPtr dwInstance, uint fdwOpen);
        [DllImport("winmm.dll")]
        static extern uint waveOutPrepareHeader(IntPtr hwo, IntPtr pwh, uint cbwh);
        [DllImport("winmm.dll")]
        static extern uint waveOutUnprepareHeader(IntPtr hwo, IntPtr pwh, uint cbwh);
        [DllImport("winmm.dll")]
        static extern uint waveOutWrite(IntPtr hwo, IntPtr pwh, uint cbwh);
        [DllImport("winmm.dll")]
        static extern uint waveOutReset(IntPtr hwo);
        [DllImport("winmm.dll")]
        static extern uint waveOutClose(IntPtr hwo);

        struct Voice
        {
            public float[] Samples;
            public int Pos;
            public float Gain;
        }

        public const int BongoSoundMute = 0, BongoSoundMech = 1, BongoSoundSlap = 2;

        readonly object gate = new object();
        readonly Voice[] voices = new Voice[6];
        readonly Random rng = new Random();
        float[][] meows;
        float[][] trills;
        float[][] chatters;
        float[][] swatClips;
        float[][] bongoMechClips;
        float[][] bongoSlapClips;
        float[] bongoClickLClip, bongoClickRClip;
        float[] tugStartClip, tugEndClip, packClip, unpackClip, purrClip;
        int lastSwatTick, lastBongoKeyTick;
        bool hasSwatTick, hasBongoKeyTick;
        bool enabled = true, disposed;
        float purrTargetLevel, purrEnv;
        int purrPos;
        Thread worker;
        AutoResetEvent wakeEvent;

        public bool Enabled
        {
            get { lock (gate) { return enabled; } }
            set
            {
                lock (gate) {
                    enabled = value;
                    if (!enabled) {
                        purrTargetLevel = 0;
                        for (int i = 0; i < voices.Length; i++) voices[i].Samples = null;
                    }
                    if (wakeEvent != null) wakeEvent.Set();
                }
            }
        }

        BreedSpec activePet;
        float[] callClip, responseClip, sleepClip;
        public void SelectPet(BreedSpec pet)
        {
            if(activePet==pet) return;
            lock(gate) {
                activePet=pet;
                callClip=responseClip=sleepClip=null;
                purrPos=0;
                purrEnv=purrTargetLevel=0;
            }
        }

        bool PlayAnimalCall(bool brief)
        {
            if(activePet==null || activePet.Kind==AnimalKind.Cat) return false;
            if(brief && responseClip==null) responseClip=BuildAnimalCall(activePet,true);
            if(!brief && callClip==null) callClip=BuildAnimalCall(activePet,false);
            EnqueueVoice(brief?responseClip:callClip,brief?.56f:.88f);
            return true;
        }

        public void PlayMeow(double pitchScale = 1.0)
        {
            lock (gate) {
                if (disposed || !enabled) return;
                if(PlayAnimalCall(false)) return;
                EnsureClips();
                int idx = Math.Max(0, Math.Min(meows.Length - 1,
                    (int)Math.Round((pitchScale - 0.84) / 0.36 * (meows.Length - 1)) + rng.Next(-1, 2)));
                idx = Math.Max(0, Math.Min(meows.Length - 1, idx));
                EnqueueVoice(meows[idx], 1.0f);
            }
        }

        public void PlaySwat()
        {
            lock (gate) {
                if (disposed || !enabled) return;
                int now = Environment.TickCount;
                if (hasSwatTick && unchecked(now - lastSwatTick) < 55) return;
                lastSwatTick = now;
                hasSwatTick = true;
                EnsureClips();
                float[] clip = swatClips[rng.Next(swatClips.Length)];
                float gain = 0.88f + (float)(rng.NextDouble() * 0.18);
                EnqueueVoice(clip, gain);
            }
        }

        public void PlayTugStart()
        {
            lock (gate) {
                if (disposed || !enabled) return;
                if(PlayAnimalCall(true)) return;
                EnsureClips();
                EnqueueVoice(tugStartClip, 1.0f);
            }
        }

        public void PlayTugEnd()
        {
            lock (gate) {
                if (disposed || !enabled) return;
                EnsureClips();
                EnqueueVoice(tugEndClip, 1.0f);
            }
        }

        public void PlayPack()
        {
            lock (gate) {
                if (disposed || !enabled) return;
                EnsureClips();
                EnqueueVoice(packClip, 1.0f);
            }
        }

        public void PlayUnpack()
        {
            lock (gate) {
                if (disposed || !enabled) return;
                EnsureClips();
                EnqueueVoice(unpackClip, 1.0f);
            }
        }

        public void PlayTrill(double pitchScale = 1.0)
        {
            lock (gate) {
                if (disposed || !enabled) return;
                if(PlayAnimalCall(true)) return;
                EnsureClips();
                int idx = Math.Max(0, Math.Min(trills.Length - 1,
                    (int)Math.Round((pitchScale - 0.86) / 0.30 * (trills.Length - 1))));
                EnqueueVoice(trills[idx], 1.0f);
            }
        }

        public void PlayChatter(double pitchScale = 1.0)
        {
            lock (gate) {
                if (disposed || !enabled) return;
                if(PlayAnimalCall(true)) return;
                EnsureClips();
                int idx = Math.Max(0, Math.Min(chatters.Length - 1,
                    (int)Math.Round((pitchScale - 0.86) / 0.30 * (chatters.Length - 1))));
                EnqueueVoice(chatters[idx], 1.0f);
            }
        }

        public void PlayBongoKey(int style)
        {
            if (style != BongoSoundMech && style != BongoSoundSlap) return;
            lock (gate) {
                if (disposed || !enabled) return;
                int now = Environment.TickCount;
                if (hasBongoKeyTick && unchecked(now - lastBongoKeyTick) < 18) return;
                lastBongoKeyTick = now;
                hasBongoKeyTick = true;
                EnsureClips();
                float[][] bank = style == BongoSoundMech ? bongoMechClips : bongoSlapClips;
                float[] clip = bank[rng.Next(bank.Length)];
                float gain = 0.86f + (float)(rng.NextDouble() * 0.22);
                EnqueueVoice(clip, gain);
            }
        }

        public void PlayBongoClick(int style, bool right)
        {
            if (style == BongoSoundMute) return;
            lock (gate) {
                if (disposed || !enabled) return;
                EnsureClips();
                float[] clip = right ? bongoClickRClip : bongoClickLClip;
                float gain = 0.88f + (float)(rng.NextDouble() * 0.16);
                EnqueueVoice(clip, gain);
            }
        }

        public void SetPurr(bool on)
        {
            SetPurr(on ? 0.62f : 0f);
        }

        public void SetPurr(float level)
        {
            lock (gate) {
                if (disposed) return;
                float next = enabled ? Math.Max(0f, Math.Min(1.25f, level)) : 0f;
                if (Math.Abs(purrTargetLevel - next) < 0.015f) return;
                purrTargetLevel = next;
                if(next>.01f && sleepClip==null && activePet!=null && activePet.Kind!=AnimalKind.Cat)
                    sleepClip=BuildAnimalBreath(activePet);
                if (next > 0.01f) {
                    EnsureClips();
                    EnsureWorker();
                }
                if (wakeEvent != null) wakeEvent.Set();
            }
        }

        void EnqueueVoice(float[] samples, float gain)
        {
            int slot = -1;
            int oldestPos = -1;
            for (int i = 0; i < voices.Length; i++) {
                if (voices[i].Samples == null) { slot = i; break; }
                if (voices[i].Pos > oldestPos) { oldestPos = voices[i].Pos; slot = i; }
            }
            voices[slot] = new Voice { Samples = samples, Pos = 0, Gain = gain };
            EnsureWorker();
            if (wakeEvent != null) wakeEvent.Set();
        }

        void EnsureWorker()
        {
            if (worker != null) return;
            wakeEvent = new AutoResetEvent(false);
            worker = new Thread(AudioLoop) { IsBackground = true, Name = "CatNativeAudio" };
            worker.Start();
        }

        void EnsureClips()
        {
            if (meows != null) return;
            meows = new float[9][];
            for (int i = 0; i < meows.Length; i++)
                meows[i] = BuildMeow(0.84 + 0.045 * i, 0.85);
            trills = new float[5][];
            chatters = new float[5][];
            for (int i = 0; i < 5; i++) {
                double p = 0.86 + 0.075 * i;
                trills[i] = BuildTrill(p);
                chatters[i] = BuildChatter(p);
            }
            swatClips = new float[][] { BuildSwat(17, 580), BuildSwat(23, 660), BuildSwat(31, 760) };
            bongoMechClips = new float[][] { BuildBongoMech(11, 0.94), BuildBongoMech(29, 1.00), BuildBongoMech(47, 1.07) };
            bongoSlapClips = new float[][] { BuildBongoSlap(13, 0.94), BuildBongoSlap(37, 1.00), BuildBongoSlap(53, 1.07) };
            bongoClickLClip = BuildBongoClick(false);
            bongoClickRClip = BuildBongoClick(true);
            tugStartClip = BuildTugStart();
            tugEndClip = BuildTugEnd();
            packClip = BuildPack();
            unpackClip = BuildUnpack();
            purrClip = BuildPurr();
        }

        bool HasWorkLocked()
        {
            if (purrTargetLevel > 0.005f || purrEnv > 0.001f) return true;
            for (int i = 0; i < voices.Length; i++)
                if (voices[i].Samples != null) return true;
            return false;
        }

        void FillChunk(short[] dst)
        {
            lock (gate) {
                float[] loop=sleepClip??purrClip;
                float purrTarget = enabled ? purrTargetLevel : 0.0f;
                float purrStep = 1.0f / (SampleRate * 0.35f);
                for (int i = 0; i < dst.Length; i++) {
                    float sum = 0;
                    if (loop != null && (purrEnv > 0.0005f || purrTarget > 0.005f)) {
                        if (purrEnv < purrTarget) purrEnv = Math.Min(purrTarget, purrEnv + purrStep);
                        else if (purrEnv > purrTarget) purrEnv = Math.Max(purrTarget, purrEnv - purrStep);
                        sum += loop[purrPos] * purrEnv;
                        if (++purrPos >= loop.Length) purrPos = 0;
                    }
                    for (int v = 0; v < voices.Length; v++) {
                        float[] s = voices[v].Samples;
                        if (s == null) continue;
                        int p = voices[v].Pos++;
                        if (p < s.Length) sum += s[p] * voices[v].Gain;
                        if (voices[v].Pos >= s.Length) voices[v].Samples = null;
                    }
                    if (!enabled) sum = 0;
                    if (sum > 0.95f) sum = 0.95f;
                    else if (sum < -0.95f) sum = -0.95f;
                    dst[i] = (short)(sum * 32767f);
                }
            }
        }

        void AudioLoop()
        {
            var doneEvent = new AutoResetEvent(false);
            var headers = new WAVEHDR[ChunkCount];
            GCHandle headersPin = GCHandle.Alloc(headers, GCHandleType.Pinned);
            IntPtr headersBase = headersPin.AddrOfPinnedObject();
            int hdrStride = Marshal.SizeOf(typeof(WAVEHDR));
            uint hdrSize = (uint)hdrStride;
            var buffers = new short[ChunkCount][];
            var pins = new GCHandle[ChunkCount];
            for (int i = 0; i < ChunkCount; i++) {
                buffers[i] = new short[ChunkSamples];
                pins[i] = GCHandle.Alloc(buffers[i], GCHandleType.Pinned);
            }
            IntPtr hwo = IntPtr.Zero;
            int idleChunks = 0, stuckWaits = 0;
            try {
                while (true) {
                    bool stop, active;
                    lock (gate) { stop = disposed; active = HasWorkLocked(); }
                    if (stop) break;
                    if (!active && hwo == IntPtr.Zero) {
                        wakeEvent.WaitOne(250);
                        continue;
                    }
                    if (hwo == IntPtr.Zero) {
                        var fmt = new WAVEFORMATEX {
                            wFormatTag = 1, // WAVE_FORMAT_PCM
                            nChannels = 1,
                            nSamplesPerSec = SampleRate,
                            wBitsPerSample = 16,
                            nBlockAlign = 2,
                            nAvgBytesPerSec = SampleRate * 2
                        };
                        if (waveOutOpen(out hwo, WAVE_MAPPER, ref fmt, doneEvent.SafeWaitHandle.DangerousGetHandle(),
                            IntPtr.Zero, CALLBACK_EVENT) != 0) {
                            // No audio device available: drop queued voices and back off silently.
                            lock (gate) {
                                purrEnv = 0;
                                for (int i = 0; i < voices.Length; i++) voices[i].Samples = null;
                            }
                            hwo = IntPtr.Zero;
                            wakeEvent.WaitOne(1000);
                            continue;
                        }
                        for (int i = 0; i < ChunkCount; i++) {
                            headers[i] = new WAVEHDR {
                                lpData = pins[i].AddrOfPinnedObject(),
                                dwBufferLength = (uint)(ChunkSamples * 2)
                            };
                            IntPtr hdrPtr = new IntPtr(headersBase.ToInt64() + (long)i * hdrStride);
                            uint prepRes = waveOutPrepareHeader(hwo, hdrPtr, hdrSize);
                            FillChunk(buffers[i]);
                            uint writeRes = prepRes == 0 ? waveOutWrite(hwo, hdrPtr, hdrSize) : prepRes;
                            if (writeRes != 0) {
                                CloseDevice(ref hwo, headers, headersBase, hdrStride);
                                lock (gate) {
                                    purrEnv = 0;
                                    for (int v = 0; v < voices.Length; v++) voices[v].Samples = null;
                                }
                                break;
                            }
                        }
                        if (hwo == IntPtr.Zero) {
                            wakeEvent.WaitOne(1000);
                            continue;
                        }
                        idleChunks = 0;
                    }

                    doneEvent.WaitOne(80);
                    bool anyBusy = false, anyDone = false, writeFailed = false;
                    lock (gate) { stop = disposed; active = HasWorkLocked(); }
                    if (stop) break;
                    for (int i = 0; i < ChunkCount; i++) {
                        if ((headers[i].dwFlags & WHDR_DONE) == 0) { anyBusy = true; continue; }
                        anyDone = true;
                        if (active || idleChunks < 24) {
                            FillChunk(buffers[i]);
                            if (!active) idleChunks++;
                            else idleChunks = 0;
                            IntPtr hdrPtr = new IntPtr(headersBase.ToInt64() + (long)i * hdrStride);
                            if (waveOutWrite(hwo, hdrPtr, hdrSize) != 0) {
                                writeFailed = true;
                                break;
                            }
                            anyBusy = true;
                        }
                    }
                    if (anyDone) stuckWaits = 0;
                    else if (anyBusy) stuckWaits++;
                    if (writeFailed || stuckWaits >= 18) {
                        stuckWaits = 0;
                        CloseDevice(ref hwo, headers, headersBase, hdrStride);
                        lock (gate) {
                            purrEnv = 0;
                            for (int v = 0; v < voices.Length; v++) voices[v].Samples = null;
                        }
                        wakeEvent.WaitOne(1000);
                        continue;
                    }
                    if (!active && !anyBusy) {
                        stuckWaits = 0;
                        CloseDevice(ref hwo, headers, headersBase, hdrStride);
                    }
                }
            } catch {
                // Never let an audio subsystem hiccup crash the desktop pet.
            } finally {
                CloseDevice(ref hwo, headers, headersBase, hdrStride);
                if (headersPin.IsAllocated) headersPin.Free();
                for (int i = 0; i < ChunkCount; i++)
                    if (pins[i].IsAllocated) pins[i].Free();
                doneEvent.Dispose();
            }
        }

        static void CloseDevice(ref IntPtr hwo, WAVEHDR[] headers, IntPtr headersBase, int hdrStride)
        {
            if (hwo == IntPtr.Zero) return;
            try {
                waveOutReset(hwo);
                uint size = (uint)hdrStride;
                for (int i = 0; i < headers.Length; i++) {
                    if (headers[i].lpData != IntPtr.Zero) {
                        IntPtr hdrPtr = new IntPtr(headersBase.ToInt64() + (long)i * hdrStride);
                        waveOutUnprepareHeader(hwo, hdrPtr, size);
                    }
                }
                waveOutClose(hwo);
            } catch { }
            hwo = IntPtr.Zero;
        }

        public void Dispose()
        {
            Thread t;
            lock (gate) {
                if (disposed) return;
                disposed = true;
                enabled = false;
                purrTargetLevel = 0;
                t = worker;
                if (wakeEvent != null) wakeEvent.Set();
            }
            if (t != null) t.Join(400);
            if (wakeEvent != null) { wakeEvent.Dispose(); wakeEvent = null; }
        }

        // ---- Procedural DSP Synthesis (matching web/sound.js + web/tug.js) ----

        static double ExpRamp(double v0, double v1, double u)
        {
            u = Math.Max(0, Math.Min(1, u));
            return v0 * Math.Pow(v1 / v0, u);
        }

        struct Biquad
        {
            double b0, b1, b2, a1, a2, z1, z2;

            public void SetBandpass(double fc, double q)
            {
                double w0 = 2 * Math.PI * Math.Max(20, Math.Min(SampleRate * 0.45, fc)) / SampleRate;
                double alpha = Math.Sin(w0) / (2 * q);
                double a0 = 1 + alpha;
                b0 = alpha / a0;
                b1 = 0;
                b2 = -alpha / a0;
                a1 = -2 * Math.Cos(w0) / a0;
                a2 = (1 - alpha) / a0;
            }

            public void SetLowpass(double fc, double q)
            {
                double w0 = 2 * Math.PI * Math.Max(20, Math.Min(SampleRate * 0.45, fc)) / SampleRate;
                double c = Math.Cos(w0);
                double alpha = Math.Sin(w0) / (2 * q);
                double a0 = 1 + alpha;
                b0 = ((1 - c) * 0.5) / a0;
                b1 = (1 - c) / a0;
                b2 = b0;
                a1 = -2 * c / a0;
                a2 = (1 - alpha) / a0;
            }

            public double Process(double x)
            {
                double y = b0 * x + z1;
                z1 = b1 * x - a1 * y + z2;
                z2 = b2 * x - a2 * y;
                return y;
            }
        }

        internal static float[] BuildMeow(double pitch, double loud)
        {
            int n = (int)(SampleRate * 0.54);
            var outBuf = new float[n];
            double phase = 0;
            var bp = new Biquad();
            double amp = Math.Max(0.15, Math.Min(1.0, loud)) * 0.28;
            for (int i = 0; i < n; i++) {
                double t = (double)i / SampleRate;
                double baseFreq;
                if (t < 0.13) baseFreq = ExpRamp(430 * pitch, 760 * pitch, t / 0.13);
                else if (t < 0.26) baseFreq = ExpRamp(760 * pitch, 660 * pitch, (t - 0.13) / 0.13);
                else baseFreq = ExpRamp(660 * pitch, 430 * pitch, (t - 0.26) / 0.20);
                double freq = baseFreq + Math.Sin(2 * Math.PI * 7.5 * t) * 14 * pitch;
                phase += freq / SampleRate;
                phase -= Math.Floor(phase);
                double saw = 2 * phase - 1;

                double fc = t < 0.14
                    ? ExpRamp(900 * pitch, 1900 * pitch, t / 0.14)
                    : ExpRamp(1900 * pitch, 1100 * pitch, (t - 0.14) / 0.28);
                bp.SetBandpass(fc, 1.6);
                double env;
                if (t < 0.045) env = t / 0.045;
                else if (t < 0.24) env = 1.0 - 0.09 * (t - 0.045) / 0.195;
                else if (t < 0.50) env = 0.91 * Math.Pow(0.001, (t - 0.24) / 0.26);
                else env = 0;
                outBuf[i] = (float)(bp.Process(saw) * env * amp);
            }
            return outBuf;
        }

        internal static float[] BuildSwat() { return BuildSwat(17, 650); }

        internal static float[] BuildSwat(int seed, double cutoff)
        {
            int n = (int)(SampleRate * 0.12);
            var outBuf = new float[n];
            var r = new Random(seed);
            var lp = new Biquad();
            lp.SetLowpass(cutoff, 0.8);
            for (int i = 0; i < n; i++) {
                double t = (double)i / SampleRate;
                double white = r.NextDouble() * 2 - 1;
                double env = t < 0.012 ? t / 0.012 : Math.Pow(0.001, Math.Min(1, (t - 0.012) / 0.10));
                outBuf[i] = (float)(lp.Process(white) * env * 0.14);
            }
            return outBuf;
        }

        internal static float[] BuildTugStart()
        {
            int n = (int)(SampleRate * 0.29);
            var outBuf = new float[n];
            double phase = 0;
            var lp = new Biquad();
            lp.SetLowpass(520, 1.2);
            for (int i = 0; i < n; i++) {
                double t = (double)i / SampleRate;
                double baseFreq = t < 0.10 ? 165 - 25 * (t / 0.10) : 140 - 20 * Math.Min(1, (t - 0.10) / 0.14);
                double freq = baseFreq + Math.Sin(2 * Math.PI * 17 * t) * 10;
                phase += freq / SampleRate;
                phase -= Math.Floor(phase);
                double saw = 2 * phase - 1;
                double env;
                if (t < 0.03) env = t / 0.03;
                else if (t < 0.14) env = 1.0 - 0.20 * (t - 0.03) / 0.11;
                else if (t < 0.27) env = 0.80 * Math.Pow(0.001, (t - 0.14) / 0.13);
                else env = 0;
                outBuf[i] = (float)(lp.Process(saw) * env * 0.12);
            }
            return outBuf;
        }

        internal static float[] BuildTugEnd()
        {
            int n = (int)(SampleRate * 0.17);
            var outBuf = new float[n];
            double phase = 0;
            for (int i = 0; i < n; i++) {
                double t = (double)i / SampleRate;
                double freq = ExpRamp(420, 110, Math.Min(1, t / 0.11));
                phase += freq / SampleRate;
                double sine = Math.Sin(2 * Math.PI * phase);
                double env = t < 0.015 ? t / 0.015 : Math.Pow(0.001, Math.Min(1, (t - 0.015) / 0.145));
                outBuf[i] = (float)(sine * env * 0.15);
            }
            return outBuf;
        }

        internal static float[] BuildPack()
        {
            // Tactile paper fold rustle + crisp tape-seal pop (~0.22s).
            int n = (int)(SampleRate * 0.22);
            var outBuf = new float[n];
            var r = new Random(29);
            var bp = new Biquad();
            double phase = 0;
            for (int i = 0; i < n; i++) {
                double t = (double)i / SampleRate;
                double s = 0;
                // 0..0.15s: quick kraft paper rustle sweep
                if (t < 0.15) {
                    bp.SetBandpass(1100 + 1500 * (t / 0.15), 1.4);
                    double env = t < 0.02 ? t / 0.02 : Math.Pow(0.01, (t - 0.02) / 0.13);
                    s += bp.Process(r.NextDouble() * 2 - 1) * env * 0.14;
                }
                // 0.11..0.20s: cheerful little box-seal pop
                if (t >= 0.11 && t < 0.20) {
                    double u = (t - 0.11) / 0.09;
                    double f = ExpRamp(290, 560, Math.Min(1, u / 0.65));
                    phase += f / SampleRate;
                    double env = u < 0.14 ? u / 0.14 : Math.Pow(0.002, (u - 0.14) / 0.86);
                    s += Math.Sin(2 * Math.PI * phase) * env * 0.13;
                }
                outBuf[i] = (float)s;
            }
            return outBuf;
        }

        internal static float[] BuildUnpack()
        {
            // Crisp ribbon untie pop + warm two-note unboxing sparkle chime (~0.30s).
            int n = (int)(SampleRate * 0.30);
            var outBuf = new float[n];
            double pPop = 0, pBell1 = 0, pBell2 = 0;
            for (int i = 0; i < n; i++) {
                double t = (double)i / SampleRate;
                double s = 0;
                if (t < 0.07) {
                    double u = t / 0.07;
                    pPop += ExpRamp(540, 230, u) / SampleRate;
                    double env = u < 0.15 ? u / 0.15 : Math.Pow(0.002, (u - 0.15) / 0.85);
                    s += Math.Sin(2 * Math.PI * pPop) * env * 0.12;
                }
                if (t >= 0.045 && t < 0.22) {
                    double u = (t - 0.045) / 0.175;
                    pBell1 += 587.33 / SampleRate; // D5
                    double env = u < 0.06 ? u / 0.06 : Math.Pow(0.002, (u - 0.06) / 0.94);
                    s += Math.Sin(2 * Math.PI * pBell1) * env * 0.10;
                }
                if (t >= 0.115) {
                    double u = (t - 0.115) / 0.185;
                    pBell2 += 880.0 / SampleRate; // A5
                    double env = u < 0.06 ? u / 0.06 : Math.Pow(0.002, (u - 0.06) / 0.94);
                    s += Math.Sin(2 * Math.PI * pBell2) * env * 0.11;
                }
                outBuf[i] = (float)s;
            }
            return outBuf;
        }

        internal static float[] BuildTrill(double pitch)
        {
            // Signature feline "Brrp!" activation trill (~0.24s): rising warm chirp with 28 Hz rolled-R flutter.
            int n = (int)(SampleRate * 0.24);
            var outBuf = new float[n];
            double phase = 0;
            var bp = new Biquad();
            for (int i = 0; i < n; i++) {
                double t = (double)i / SampleRate;
                double u = t / 0.24;
                double baseFreq = ExpRamp(265 * pitch, 560 * pitch, Math.Pow(u, 0.85));
                double roll = 0.56 + 0.44 * Math.Sin(2 * Math.PI * 28.0 * t);
                double freq = baseFreq * (1.0 + 0.045 * Math.Sin(2 * Math.PI * 28.0 * t));
                phase += freq / SampleRate;
                phase -= Math.Floor(phase);
                double tone = (2 * phase - 1) * 0.55 + Math.Sin(2 * Math.PI * phase) * 0.45;
                bp.SetBandpass(ExpRamp(640 * pitch, 1480 * pitch, u), 1.55);
                double env = t < 0.025 ? t / 0.025 : (u < 0.72 ? 1.0 : Math.Pow(0.002, (u - 0.72) / 0.28));
                outBuf[i] = (float)(bp.Process(tone) * roll * env * 0.24);
            }
            return outBuf;
        }

        internal static float[] BuildChatter(double pitch)
        {
            // Cute feline bird-watching "ek-ek-ek" staccato hunter chatter (~0.34s, 3 crisp micro-chirps).
            int n = (int)(SampleRate * 0.34);
            var outBuf = new float[n];
            var r = new Random(73);
            var bp = new Biquad();
            double phase = 0;
            double[] starts = { 0.01, 0.115, 0.22 };
            double pulseDur = 0.062;
            for (int i = 0; i < n; i++) {
                double t = (double)i / SampleRate;
                double s = 0;
                for (int p = 0; p < starts.Length; p++) {
                    double lt = t - starts[p];
                    if (lt < 0 || lt >= pulseDur) continue;
                    double u = lt / pulseDur;
                    double f = ExpRamp((920 + p * 85) * pitch, (1320 + p * 70) * pitch, u);
                    phase += f / SampleRate;
                    phase -= Math.Floor(phase);
                    double src = (2 * phase - 1) * 0.7 + (r.NextDouble() * 2 - 1) * 0.3;
                    bp.SetBandpass((1250 + p * 120) * pitch, 2.2);
                    double env = u < 0.12 ? u / 0.12 : Math.Pow(0.002, (u - 0.12) / 0.88);
                    s += bp.Process(src) * env * 0.16;
                }
                outBuf[i] = (float)s;
            }
            return outBuf;
        }

        // Original non-musical effects, generated once per selected pet.
        internal static float[] BuildAnimalCall(BreedSpec pet,bool brief)
        {
            bool dog=pet.Kind==AnimalKind.Dog, thump=pet.Kind==AnimalKind.Rabbit;
            double pitch=pet.Key=="golden"?153:pet.Key=="pug"?302:pet.Key=="dachshund"?246:195;
            double duration=brief?.17:dog?.34:thump?.38:.32;
            var result=new float[(int)(SampleRate*duration)];
            var noise=new Random(31);
            var filter=new Biquad();
            filter.SetLowpass(thump?480:dog?2400:3900,.75);
            double phase=0;
            for(int i=0;i<result.Length;i++) {
                double t=i/(double)SampleRate;
                bool second=!dog && !brief && t>=.17;
                double local=second?t-.17:t;
                double u=local/(dog||brief?duration:.16);
                if(u>=1) continue;
                double hiss=noise.NextDouble()*2-1;
                double f=thump?85+108*Math.Exp(-local*55):dog?
                    pitch*(.85+.65*Math.Sin(Math.PI*Math.Pow(u,.55))+.06*hiss):
                    (second?1440:1790)*(1+.32*Math.Sin(5*u)+.035*Math.Sin(47*u));
                phase+=2*Math.PI*f*(brief?1.12:1)/SampleRate;
                double env=Math.Min(1,local/(thump?.002:.014))*Math.Pow(1-u,thump?3:1.4);
                double v=thump?.68*Math.Sin(phase)+.38*hiss*Math.Exp(-local*45):
                    dog?.38*Math.Tanh(2.1*Math.Sin(phase)+1.1*Math.Sin(phase*2)+.66*Math.Sin(phase*3))+
                        .2*Math.Sin(phase*4)+.17*hiss:
                    .29*Math.Sin(phase)+.06*Math.Sin(2*phase);
                result[i]=(float)(filter.Process(v)*env*(second?.75:1));
            }
            return result;
        }

        internal static float[] BuildAnimalBreath(BreedSpec pet)
        {
            bool dog=pet.Kind==AnimalKind.Dog;
            var result=new float[SampleRate*2];
            var rng=new Random(83);
            var lp=new Biquad();
            lp.SetLowpass(dog?370:930,.75);
            for(int i=0;i<result.Length;i++) {
                double t=i/(double)SampleRate;
                double breath=Math.Sin(Math.PI*t*(dog?1:pet.Kind==AnimalKind.Rabbit?2:3));
                double airflow=lp.Process(rng.NextDouble()*2-1);
                result[i]=(float)(breath*breath*(.155*airflow+(dog?.016*Math.Sin(2*Math.PI*94*t):0)));
            }
            return result;
        }

        internal static float[] BuildPurr()
        {
            // Exact integer number of 23 Hz cycles over 2.0 seconds for a seamless loop.
            int n = SampleRate * 2;
            var raw = new float[n];
            var r = new Random(41);
            var lp = new Biquad();
            lp.SetLowpass(240, 0.6);
            double last = 0;
            for (int i = 0; i < n; i++) {
                double white = r.NextDouble() * 2 - 1;
                last = (last + 0.02 * white) / 1.02;
                double t = (double)i / SampleRate;
                double lfo = 0.06 + 0.055 * Math.Sin(2 * Math.PI * 23 * t);
                raw[i] = (float)(lp.Process(last * 3.5) * lfo);
            }
            // Crossfade loop seam over the last 40ms to guarantee click-free looping.
            int fade = SampleRate / 25;
            for (int i = 0; i < fade; i++) {
                float u = (float)i / fade;
                raw[n - fade + i] = raw[n - fade + i] * (1 - u) + raw[i] * u;
            }
            return raw;
        }

        internal static float[] BuildBongoMech(int seed, double pitchScale)
        {
            // Crisp mechanical switch "thock": 18ms bandpass transient + warm pitch-drop body (~0.052s).
            int n = (int)(SampleRate * 0.052);
            var outBuf = new float[n];
            var r = new Random(seed);
            var bp = new Biquad();
            bp.SetBandpass(2400.0 * pitchScale, 1.8);
            double phase = 0;
            for (int i = 0; i < n; i++) {
                double t = (double)i / SampleRate;
                double clickEnv = t < 0.022 ? Math.Exp(-t / 0.0055) : 0.0;
                double click = bp.Process((r.NextDouble() * 2 - 1) * clickEnv) * 0.48;
                double freq = ExpRamp(240.0 * pitchScale, 90.0 * pitchScale, Math.Min(1.0, t / 0.042));
                phase += freq / SampleRate;
                phase -= Math.Floor(phase);
                double tri = 2.0 * Math.Abs(2.0 * phase - 1.0) - 1.0;
                double bodyEnv = (t < 0.002 ? t / 0.002 : 1.0) * Math.Exp(-t / 0.014);
                double body = (tri * 0.65 + Math.Sin(2 * Math.PI * phase) * 0.35) * bodyEnv * 0.36;
                double fade = i >= n - 40 ? (double)(n - 1 - i) / 40.0 : 1.0;
                outBuf[i] = (float)Math.Max(-0.65, Math.Min(0.65, (click + body) * fade));
            }
            return outBuf;
        }

        internal static float[] BuildBongoSlap(int seed, double pitchScale)
        {
            // Soft hollow Bongo Cat table slap: warm damped sine drop + lowpass palm thud (~0.088s).
            int n = (int)(SampleRate * 0.088);
            var outBuf = new float[n];
            var r = new Random(seed);
            var lp = new Biquad();
            lp.SetLowpass(950.0 * pitchScale, 0.85);
            double phase = 0;
            for (int i = 0; i < n; i++) {
                double t = (double)i / SampleRate;
                double freq = ExpRamp(340.0 * pitchScale, 135.0 * pitchScale, Math.Min(1.0, t / 0.075));
                phase += freq / SampleRate;
                double toneEnv = (t < 0.0025 ? t / 0.0025 : 1.0) * Math.Exp(-t / 0.024);
                double tone = Math.Sin(2 * Math.PI * phase) * toneEnv * 0.42;
                double palmEnv = t < 0.028 ? Math.Exp(-t / 0.0065) : 0.0;
                double palm = lp.Process((r.NextDouble() * 2 - 1) * palmEnv) * 0.38;
                double fade = i >= n - 60 ? (double)(n - 1 - i) / 60.0 : 1.0;
                outBuf[i] = (float)Math.Max(-0.68, Math.Min(0.68, (tone + palm) * fade));
            }
            return outBuf;
        }

        internal static float[] BuildBongoClick(bool right)
        {
            // Crisp mouse micro-switch tick padded gently to >=1000 samples (~0.048s) for clean tail & verification.
            int n = 1056;
            var outBuf = new float[n];
            var r = new Random(right ? 97 : 61);
            var bp = new Biquad();
            bp.SetBandpass(right ? 3150.0 : 3550.0, 3.0);
            for (int i = 0; i < n; i++) {
                double t = (double)i / SampleRate;
                double env = t < 0.018 ? (t < 0.0008 ? t / 0.0008 : Math.Exp(-t / 0.0038)) : 0.0;
                double tick = bp.Process((r.NextDouble() * 2 - 1) * env) * 0.56;
                outBuf[i] = (float)Math.Max(-0.62, Math.Min(0.62, tick));
            }
            return outBuf;
        }
    }
}
