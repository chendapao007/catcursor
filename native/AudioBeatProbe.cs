using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace CatCursorLite
{
    // Read-only Windows Core Audio render loopback spectrum analyzer (WASAPI Loopback 1024-pt FFT)
    // with automatic fallback to scalar IAudioMeterInformation.GetPeakValue.
    // - Zero microphone access, zero audio recording, zero disk I/O: analyzes render mix in RAM only.
    // - Polls on a low-priority background MTA thread; sleeps when disabled or paused.
    // - Cleanly recovers from audio device hot-plug, RDP, or headless environments.
    sealed class AudioBeatProbe : IDisposable
    {
        static readonly Guid ClsidDeviceEnumerator = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
        static readonly Guid IidAudioMeterInformation = new Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064");
        static readonly Guid IidAudioClient = new Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
        static readonly Guid IidAudioCaptureClient = new Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317");

        const int FftSize = 1024;
        const int BandCount = 16;
        const uint AudclntStreamFlagsLoopback = 0x00020000;
        const uint AudclntBufferFlagsSilent = 0x2;

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IMMDeviceCollection ppDevices);
            [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out uint pcDevices);
            [PreserveSig] int Item(uint nDevice, out IMMDevice ppDevice);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams,
                [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
            [PreserveSig] int OpenPropertyStore(int stgmAccess, out IntPtr ppProps);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
        }

        [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioMeterInformation
        {
            [PreserveSig] int GetPeakValue(out float pfPeak);
        }

        [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioClient
        {
            [PreserveSig] int Initialize(int shareMode, uint streamFlags, long hnsBufferDuration,
                long hnsPeriodicity, IntPtr pFormat, IntPtr audioSessionGuid);
            [PreserveSig] int GetBufferSize(out uint pNumBufferFrames);
            [PreserveSig] int GetStreamLatency(out long phnsLatency);
            [PreserveSig] int GetCurrentPadding(out uint pNumPaddingFrames);
            [PreserveSig] int IsFormatSupported(int shareMode, IntPtr pFormat, out IntPtr ppClosestMatch);
            [PreserveSig] int GetMixFormat(out IntPtr ppDeviceFormat);
            [PreserveSig] int GetDevicePeriod(out long phnsDefaultDevicePeriod, out long phnsMinimumDevicePeriod);
            [PreserveSig] int Start();
            [PreserveSig] int Stop();
            [PreserveSig] int Reset();
            [PreserveSig] int SetEventHandle(IntPtr eventHandle);
            [PreserveSig] int GetService(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
        }

        [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioCaptureClient
        {
            [PreserveSig] int GetBuffer(out IntPtr ppData, out uint pNumFramesToRead, out uint pdwFlags,
                out ulong pu64DevicePosition, out ulong pu64QPCPosition);
            [PreserveSig] int ReleaseBuffer(uint numFramesRead);
            [PreserveSig] int GetNextPacketSize(out uint pNumFramesInNextPacket);
        }

        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly object snapGate = new object();
        readonly Thread worker;
        volatile bool disposed, enabled;

        // Published snapshot (protected by snapGate for bands/bass/peak coherence)
        float latestPeak, latestBass;
        bool latestHasSpectrum;
        readonly float[] latestBands = new float[BandCount];
        long suppressUntilTicks;

        // Pre-allocated zero-GC FFT workspace (worker thread only)
        readonly float[] ring = new float[FftSize];
        int ringPos;
        readonly double[] hann = new double[FftSize];
        readonly double[] fftRe = new double[FftSize];
        readonly double[] fftIm = new double[FftSize];
        readonly double[] mag = new double[FftSize / 2];
        readonly float[] smoothBands = new float[BandCount];
        readonly int[] bitRev = new int[FftSize];
        readonly double[] stageCos = new double[10];
        readonly double[] stageSin = new double[10];
        int cachedSampleRate, bassBinLo, bassBinHi;
        readonly int[] bandBinLo = new int[BandCount];
        readonly int[] bandBinHi = new int[BandCount];
        readonly double[] bandTilt = new double[BandCount];

        public AudioBeatProbe()
        {
            for (int i = 0; i < FftSize; i++) {
                hann[i] = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (FftSize - 1)));
                int x = i, r = 0;
                for (int b = 0; b < 10; b++) { r = (r << 1) | (x & 1); x >>= 1; }
                bitRev[i] = r;
            }
            for (int s = 0; s < 10; s++) {
                int len = 2 << s;
                double ang = -2.0 * Math.PI / len;
                stageCos[s] = Math.Cos(ang);
                stageSin[s] = Math.Sin(ang);
            }
            for (int b = 0; b < BandCount; b++) bandTilt[b] = 1.0 + b * 0.14;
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
                if (!value) ClearSnapshot();
                try { wake.Set(); } catch { }
            }
        }

        void ClearSnapshot()
        {
            lock (snapGate) {
                latestPeak = latestBass = 0f;
                latestHasSpectrum = false;
                for (int i = 0; i < BandCount; i++) latestBands[i] = 0f;
            }
        }

        // Briefly ignore peaks triggered by our own cat vocalizations when idle (caller skips during active music).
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
                lock (snapGate) { return latestPeak; }
            }
        }

        public bool TryReadFrame(out float peak, out float bass, float[] bands16)
        {
            if (!enabled || disposed || clock.ElapsedTicks < Interlocked.Read(ref suppressUntilTicks)) {
                peak = bass = 0f;
                if (bands16 != null) for (int i = 0; i < bands16.Length; i++) bands16[i] = 0f;
                return false;
            }
            lock (snapGate) {
                peak = latestPeak;
                bass = latestBass;
                if (bands16 != null) {
                    int n = Math.Min(BandCount, bands16.Length);
                    for (int i = 0; i < n; i++) bands16[i] = latestBands[i];
                }
                return latestHasSpectrum;
            }
        }

        static void SafeRelease<T>(ref T obj) where T : class
        {
            if (obj != null) {
                try { Marshal.ReleaseComObject(obj); } catch { }
                obj = null;
            }
        }

        static void SafeReleaseObj(ref object obj)
        {
            if (obj != null) {
                try { Marshal.ReleaseComObject(obj); } catch { }
                obj = null;
            }
        }

        static float Clamp01(float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v) || v < 0f) return 0f;
            return v > 1f ? 1f : v;
        }

        static bool ParseFormat(IntPtr pFmt, out int sampleRate, out int channels, out int blockAlign,
            out int bitsPerSample, out bool isFloat)
        {
            sampleRate = channels = blockAlign = bitsPerSample = 0;
            isFloat = false;
            if (pFmt == IntPtr.Zero) return false;
            ushort tag = (ushort)Marshal.ReadInt16(pFmt, 0);
            channels = (ushort)Marshal.ReadInt16(pFmt, 2);
            sampleRate = Marshal.ReadInt32(pFmt, 4);
            blockAlign = (ushort)Marshal.ReadInt16(pFmt, 12);
            bitsPerSample = (ushort)Marshal.ReadInt16(pFmt, 14);
            ushort cbSize = (ushort)Marshal.ReadInt16(pFmt, 16);
            if (tag == 3) isFloat = true;
            else if (tag == 1) isFloat = false;
            else if (tag == 0xFFFE && cbSize >= 22) {
                int subData1 = Marshal.ReadInt32(pFmt, 24);
                if (subData1 == 3) isFloat = true;
                else if (subData1 == 1) isFloat = false;
                else return false;
            } else {
                return false;
            }
            return sampleRate >= 8000 && sampleRate <= 384000 && channels >= 1 && channels <= 16 &&
                   blockAlign >= channels * (bitsPerSample / 8) &&
                   ((isFloat && bitsPerSample == 32) || (!isFloat && (bitsPerSample == 16 || bitsPerSample == 24 || bitsPerSample == 32)));
        }

        void EnsureBandCache(int sampleRate)
        {
            if (sampleRate == cachedSampleRate) return;
            cachedSampleRate = sampleRate;
            int halfN = FftSize >> 1;
            double binHz = (double)sampleRate / FftSize;
            bassBinLo = Math.Max(1, (int)Math.Floor(35.0 / binHz));
            bassBinHi = Math.Min(halfN - 1, Math.Max(bassBinLo, (int)Math.Ceiling(160.0 / binHz)));
            double fMin = 42.0;
            double fMax = Math.Min(12000.0, sampleRate * 0.46);
            double ratio = Math.Pow(fMax / fMin, 1.0 / BandCount);
            for (int b = 0; b < BandCount; b++) {
                double fl = fMin * Math.Pow(ratio, b);
                double fh = fl * ratio;
                int k0 = Math.Max(1, Math.Min(halfN - 1, (int)Math.Floor(fl / binHz)));
                int k1 = Math.Max(k0, Math.Min(halfN - 1, (int)Math.Ceiling(fh / binHz)));
                bandBinLo[b] = k0;
                bandBinHi[b] = k1;
            }
        }

        unsafe void ReadPacketMono(IntPtr pData, uint framesRead, int channels, int blockAlign,
            int bitsPerSample, bool isFloat, bool silent, ref float framePeak)
        {
            int step = Math.Max(1, blockAlign);
            float invCh = 1f / channels;
            const float inv16 = 1f / 32768f;
            const float inv24 = 1f / 8388608f;
            const float inv32 = 1f / 2147483648f;
            if (silent) {
                for (uint f = 0; f < framesRead; f++) {
                    ring[ringPos] = 0f;
                    ringPos = (ringPos + 1) & (FftSize - 1);
                }
                return;
            }
            byte* basePtr = (byte*)pData;
            for (uint f = 0; f < framesRead; f++) {
                float mono = 0f;
                byte* row = basePtr + (f * step);
                if (isFloat) {
                    float* fp = (float*)row;
                    for (int ch = 0; ch < channels; ch++) mono += fp[ch];
                } else if (bitsPerSample == 16) {
                    short* sp = (short*)row;
                    for (int ch = 0; ch < channels; ch++) mono += sp[ch] * inv16;
                } else if (bitsPerSample == 24) {
                    for (int ch = 0; ch < channels; ch++) {
                        byte* p = row + ch * 3;
                        int s24 = (p[0] | (p[1] << 8) | (p[2] << 16));
                        if ((s24 & 0x800000) != 0) s24 |= unchecked((int)0xFF000000);
                        mono += s24 * inv24;
                    }
                } else {
                    int* ip = (int*)row;
                    for (int ch = 0; ch < channels; ch++) mono += ip[ch] * inv32;
                }
                mono *= invCh;
                if (float.IsNaN(mono) || float.IsInfinity(mono)) mono = 0f;
                float abs = mono < 0f ? -mono : mono;
                if (abs > framePeak) framePeak = abs;
                ring[ringPos] = mono;
                ringPos = (ringPos + 1) & (FftSize - 1);
            }
        }

        void ComputeSpectrum(int sampleRate, out float bassEnergy)
        {
            EnsureBandCache(sampleRate);
            for (int i = 0; i < FftSize; i++) {
                float s = ring[(ringPos + i) & (FftSize - 1)];
                int ri = bitRev[i];
                fftRe[ri] = s * hann[i];
                fftIm[ri] = 0.0;
            }
            for (int stage = 0; stage < 10; stage++) {
                int len = 2 << stage;
                double wLenRe = stageCos[stage], wLenIm = stageSin[stage];
                int half = len >> 1;
                for (int i = 0; i < FftSize; i += len) {
                    double wRe = 1.0, wIm = 0.0;
                    for (int j = 0; j < half; j++) {
                        int u = i + j, v = u + half;
                        double tRe = fftRe[v] * wRe - fftIm[v] * wIm;
                        double tIm = fftRe[v] * wIm + fftIm[v] * wRe;
                        fftRe[v] = fftRe[u] - tRe;
                        fftIm[v] = fftIm[u] - tIm;
                        fftRe[u] += tRe;
                        fftIm[u] += tIm;
                        double nextRe = wRe * wLenRe - wIm * wLenIm;
                        wIm = wRe * wLenIm + wIm * wLenRe;
                        wRe = nextRe;
                    }
                }
            }
            int halfN = FftSize >> 1;
            double invN = 2.0 / FftSize;
            for (int k = 1; k < halfN; k++) {
                double m = Math.Sqrt(fftRe[k] * fftRe[k] + fftIm[k] * fftIm[k]) * invN;
                mag[k] = m;
            }

            // Dedicated kick/sub-bass band (35 - 160 Hz)
            double bassSumSq = 0.0, bassMax = 0.0;
            for (int k = bassBinLo; k <= bassBinHi; k++) {
                double m = mag[k];
                bassSumSq += m * m;
                if (m > bassMax) bassMax = m;
            }
            double bassRms = Math.Sqrt(bassSumSq / Math.Max(1, bassBinHi - bassBinLo + 1));
            double rawBass = Math.Max(bassRms * 1.95, bassMax * 1.15);
            bassEnergy = Clamp01((float)(rawBass / (rawBass + 0.34)));

            // 16 cached log-spaced frequency bands from 42 Hz to min(12 kHz, Nyquist*0.92)
            for (int b = 0; b < BandCount; b++) {
                int k0 = bandBinLo[b], k1 = bandBinHi[b];
                double sumSq = 0.0, mx = 0.0;
                for (int k = k0; k <= k1; k++) {
                    double m = mag[k];
                    sumSq += m * m;
                    if (m > mx) mx = m;
                }
                double rms = Math.Sqrt(sumSq / Math.Max(1, k1 - k0 + 1));
                float raw = Clamp01((float)Math.Pow((rms * 1.9 + mx * 0.7) * bandTilt[b], 0.68));
                float prev = smoothBands[b];
                smoothBands[b] = prev + (raw - prev) * (raw > prev ? 0.56f : 0.24f);
            }
        }

        static string TryGetDeviceId(IMMDevice dev)
        {
            if (dev == null) return null;
            try {
                string id;
                return dev.GetId(out id) == 0 ? id : null;
            } catch {
                return null;
            }
        }

        static float ProbeDevicePeak(IMMDevice dev)
        {
            if (dev == null) return 0f;
            object raw = null;
            IAudioMeterInformation m = null;
            try {
                Guid iid = IidAudioMeterInformation;
                if (dev.Activate(ref iid, 23, IntPtr.Zero, out raw) != 0 || raw == null) return 0f;
                m = raw as IAudioMeterInformation;
                if (m == null) return 0f;
                float peak = 0f;
                return m.GetPeakValue(out peak) == 0 ? Clamp01(peak) : 0f;
            } catch {
                return 0f;
            } finally {
                if (m != null) SafeRelease(ref m);
                else if (raw != null) SafeReleaseObj(ref raw);
            }
        }

        static bool TryPickBestRenderDevice(IMMDeviceEnumerator enumerator, out IMMDevice best, out string bestId)
        {
            best = null;
            bestId = null;
            if (enumerator == null) return false;

            IMMDevice defDev = null;
            float defPeak = 0f;
            try {
                if (enumerator.GetDefaultAudioEndpoint(0, 1, out defDev) != 0 || defDev == null) {
                    SafeRelease(ref defDev);
                    if (enumerator.GetDefaultAudioEndpoint(0, 0, out defDev) != 0 || defDev == null) {
                        SafeRelease(ref defDev);
                        defDev = null;
                    }
                }
                if (defDev != null) {
                    defPeak = ProbeDevicePeak(defDev);
                    if (defPeak > 0.008f) {
                        best = defDev;
                        bestId = TryGetDeviceId(defDev);
                        defDev = null;
                        return true;
                    }
                }

                IMMDeviceCollection col = null;
                IMMDevice altBest = null;
                string altBestId = null;
                float altBestPeak = defPeak;
                try {
                    if (enumerator.EnumAudioEndpoints(0, 1, out col) == 0 && col != null) {
                        uint count = 0;
                        if (col.GetCount(out count) == 0) {
                            uint limit = Math.Min(count, 16u);
                            for (uint i = 0; i < limit; i++) {
                                IMMDevice cand = null;
                                try {
                                    if (col.Item(i, out cand) != 0 || cand == null) continue;
                                    float cp = ProbeDevicePeak(cand);
                                    if (cp > 0.008f && cp > altBestPeak) {
                                        SafeRelease(ref altBest);
                                        altBest = cand;
                                        altBestId = TryGetDeviceId(cand);
                                        altBestPeak = cp;
                                        cand = null;
                                    }
                                } finally {
                                    SafeRelease(ref cand);
                                }
                            }
                        }
                    }
                } finally {
                    SafeRelease(ref col);
                }

                if (altBest != null) {
                    SafeRelease(ref defDev);
                    best = altBest;
                    bestId = altBestId;
                    return true;
                }
                if (defDev != null) {
                    best = defDev;
                    bestId = TryGetDeviceId(defDev);
                    defDev = null;
                    return true;
                }
                return false;
            } catch {
                SafeRelease(ref defDev);
                SafeRelease(ref best);
                bestId = null;
                return false;
            }
        }

        static bool ShouldRebindDuringSilence(IMMDeviceEnumerator enumerator, string boundId)
        {
            if (enumerator == null) return false;
            IMMDevice defDev = null;
            try {
                if (enumerator.GetDefaultAudioEndpoint(0, 1, out defDev) == 0 && defDev != null) {
                    string defId = TryGetDeviceId(defDev);
                    if (!string.IsNullOrEmpty(defId) && !string.Equals(defId, boundId, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            } catch {
            } finally {
                SafeRelease(ref defDev);
            }

            IMMDeviceCollection col = null;
            try {
                if (enumerator.EnumAudioEndpoints(0, 1, out col) == 0 && col != null) {
                    uint count = 0;
                    if (col.GetCount(out count) == 0) {
                        uint limit = Math.Min(count, 16u);
                        for (uint i = 0; i < limit; i++) {
                            IMMDevice cand = null;
                            try {
                                if (col.Item(i, out cand) != 0 || cand == null) continue;
                                string cid = TryGetDeviceId(cand);
                                if (!string.IsNullOrEmpty(cid) && string.Equals(cid, boundId, StringComparison.OrdinalIgnoreCase))
                                    continue;
                                if (ProbeDevicePeak(cand) > 0.008f) return true;
                            } finally {
                                SafeRelease(ref cand);
                            }
                        }
                    }
                }
            } catch {
            } finally {
                SafeRelease(ref col);
            }
            return false;
        }

        static bool TryAcquireLoopback(ref IMMDeviceEnumerator enumerator, ref IMMDevice device,
            ref IAudioClient client, ref IAudioCaptureClient capture, out string boundId,
            out int sampleRate, out int channels, out int blockAlign, out int bitsPerSample, out bool isFloat)
        {
            boundId = null;
            sampleRate = channels = blockAlign = bitsPerSample = 0;
            isFloat = false;
            SafeRelease(ref capture);
            SafeRelease(ref client);
            SafeRelease(ref device);
            IntPtr pFmt = IntPtr.Zero;
            try {
                if (enumerator == null) {
                    Type t = Type.GetTypeFromCLSID(ClsidDeviceEnumerator);
                    if (t == null) return false;
                    enumerator = Activator.CreateInstance(t) as IMMDeviceEnumerator;
                    if (enumerator == null) return false;
                }
                if (!TryPickBestRenderDevice(enumerator, out device, out boundId) || device == null) {
                    SafeRelease(ref device);
                    boundId = null;
                    return false;
                }
                Guid iidClient = IidAudioClient;
                object rawClient;
                if (device.Activate(ref iidClient, 23, IntPtr.Zero, out rawClient) != 0 || rawClient == null) {
                    SafeRelease(ref device);
                    boundId = null;
                    return false;
                }
                client = rawClient as IAudioClient;
                if (client == null) {
                    SafeReleaseObj(ref rawClient);
                    SafeRelease(ref device);
                    boundId = null;
                    return false;
                }
                if (client.GetMixFormat(out pFmt) != 0 || pFmt == IntPtr.Zero) {
                    SafeRelease(ref client); SafeRelease(ref device);
                    boundId = null;
                    return false;
                }
                if (!ParseFormat(pFmt, out sampleRate, out channels, out blockAlign, out bitsPerSample, out isFloat)) {
                    SafeRelease(ref client); SafeRelease(ref device);
                    boundId = null;
                    return false;
                }
                // 80ms shared loopback buffer (800,000 * 100ns)
                int hr = client.Initialize(0, AudclntStreamFlagsLoopback, 800000L, 0, pFmt, IntPtr.Zero);
                if (hr < 0) {
                    SafeRelease(ref client); SafeRelease(ref device);
                    boundId = null;
                    return false;
                }
                Guid iidCap = IidAudioCaptureClient;
                object rawCap;
                if (client.GetService(ref iidCap, out rawCap) != 0 || rawCap == null) {
                    SafeRelease(ref client); SafeRelease(ref device);
                    boundId = null;
                    return false;
                }
                capture = rawCap as IAudioCaptureClient;
                if (capture == null) {
                    SafeReleaseObj(ref rawCap);
                    SafeRelease(ref client); SafeRelease(ref device);
                    boundId = null;
                    return false;
                }
                if (client.Start() < 0) {
                    SafeRelease(ref capture); SafeRelease(ref client); SafeRelease(ref device);
                    boundId = null;
                    return false;
                }
                return true;
            } catch {
                SafeRelease(ref capture);
                SafeRelease(ref client);
                SafeRelease(ref device);
                SafeRelease(ref enumerator);
                boundId = null;
                return false;
            } finally {
                if (pFmt != IntPtr.Zero) Marshal.FreeCoTaskMem(pFmt);
            }
        }

        static bool TryAcquireMeter(ref IMMDeviceEnumerator enumerator, ref IMMDevice device,
            ref IAudioMeterInformation meter, out string boundId)
        {
            boundId = null;
            SafeRelease(ref meter);
            SafeRelease(ref device);
            try {
                if (enumerator == null) {
                    Type t = Type.GetTypeFromCLSID(ClsidDeviceEnumerator);
                    if (t == null) return false;
                    enumerator = Activator.CreateInstance(t) as IMMDeviceEnumerator;
                    if (enumerator == null) return false;
                }
                if (!TryPickBestRenderDevice(enumerator, out device, out boundId) || device == null) {
                    SafeRelease(ref device);
                    boundId = null;
                    return false;
                }
                Guid iid = IidAudioMeterInformation;
                object raw;
                if (device.Activate(ref iid, 23, IntPtr.Zero, out raw) != 0 || raw == null) {
                    SafeRelease(ref device);
                    boundId = null;
                    return false;
                }
                meter = raw as IAudioMeterInformation;
                if (meter == null) {
                    SafeReleaseObj(ref raw);
                    SafeRelease(ref device);
                    boundId = null;
                    return false;
                }
                return true;
            } catch {
                SafeRelease(ref meter);
                SafeRelease(ref device);
                SafeRelease(ref enumerator);
                boundId = null;
                return false;
            }
        }

        void PollLoop()
        {
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            IAudioClient client = null;
            IAudioCaptureClient capture = null;
            IAudioMeterInformation meter = null;
            int sampleRate = 48000, channels = 2, blockAlign = 8, bitsPerSample = 32;
            bool isFloat = true;
            bool ringCleared = true;
            string boundId = null;
            double lastSilenceRefresh = -10, silentSince = 0, nextRetry = 0, lastPacketTime = 0, lastSwitchCheck = 0;

            try {
                while (!disposed) {
                    if (!enabled) {
                        ClearSnapshot();
                        if (client != null) { try { client.Stop(); } catch { } }
                        SafeRelease(ref capture);
                        SafeRelease(ref client);
                        SafeRelease(ref meter);
                        SafeRelease(ref device);
                        boundId = null;
                        lastPacketTime = 0;
                        if (disposed) break;
                        wake.WaitOne(400);
                        continue;
                    }

                    double now = clock.Elapsed.TotalSeconds;
                    if (capture == null && meter == null) {
                        if (now < nextRetry) {
                            ClearSnapshot();
                            if (disposed) break;
                            wake.WaitOne(250);
                            continue;
                        }
                        if (!TryAcquireLoopback(ref enumerator, ref device, ref client, ref capture, out boundId,
                            out sampleRate, out channels, out blockAlign, out bitsPerSample, out isFloat)) {
                            if (!TryAcquireMeter(ref enumerator, ref device, ref meter, out boundId)) {
                                ClearSnapshot();
                                nextRetry = now + 3.0;
                                if (disposed) break;
                                wake.WaitOne(400);
                                continue;
                            }
                        }
                        for (int i = 0; i < ring.Length; i++) ring[i] = 0f;
                        for (int i = 0; i < BandCount; i++) smoothBands[i] = 0f;
                        ringPos = 0;
                        ringCleared = true;
                        lastPacketTime = 0;
                        lastSilenceRefresh = silentSince = lastSwitchCheck = now;
                    }

                    if (capture != null) {
                        bool failed = false;
                        float framePeak = 0f;
                        bool gotPacket = false;
                        try {
                            uint packetLen = 0;
                            int hr = capture.GetNextPacketSize(out packetLen);
                            if (hr < 0) failed = true;
                            while (!failed && packetLen > 0) {
                                IntPtr pData;
                                uint framesRead, flags;
                                ulong devPos, qpcPos;
                                hr = capture.GetBuffer(out pData, out framesRead, out flags, out devPos, out qpcPos);
                                if (hr < 0) { failed = true; break; }
                                try {
                                    gotPacket = true;
                                    bool silent = (flags & AudclntBufferFlagsSilent) != 0 || pData == IntPtr.Zero;
                                    ReadPacketMono(pData, framesRead, channels, blockAlign, bitsPerSample, isFloat, silent, ref framePeak);
                                } finally {
                                    capture.ReleaseBuffer(framesRead);
                                }
                                hr = capture.GetNextPacketSize(out packetLen);
                                if (hr < 0) { failed = true; break; }
                            }
                        } catch {
                            failed = true;
                        }

                        if (failed) {
                            try { if (client != null) client.Stop(); } catch { }
                            SafeRelease(ref capture);
                            SafeRelease(ref client);
                            SafeRelease(ref device);
                            boundId = null;
                            lastPacketTime = 0;
                            ClearSnapshot();
                            nextRetry = now + 1.2;
                            if (disposed) break;
                            wake.WaitOne(180);
                            continue;
                        }

                        if (gotPacket) {
                            lastPacketTime = now;
                            ringCleared = false;
                            float bass;
                            ComputeSpectrum(sampleRate, out bass);
                            float pClamped = Clamp01(framePeak);
                            lock (snapGate) {
                                latestPeak = pClamped;
                                latestBass = bass;
                                latestHasSpectrum = true;
                                for (int i = 0; i < BandCount; i++) latestBands[i] = smoothBands[i];
                            }
                            if (pClamped > .003f) lastSilenceRefresh = silentSince = now;
                        } else if (lastPacketTime > 0 && now - lastPacketTime >= 0.14) {
                            // Loopback stops delivering packets once all render streams pause; decay stale values to 0.
                            if (!ringCleared) {
                                for (int i = 0; i < ring.Length; i++) ring[i] = 0f;
                                ringPos = 0;
                                ringCleared = true;
                            }
                            for (int i = 0; i < BandCount; i++) {
                                smoothBands[i] *= 0.5f;
                                if (smoothBands[i] < 0.002f) smoothBands[i] = 0f;
                            }
                            lock (snapGate) {
                                latestPeak = 0f;
                                latestBass = 0f;
                                latestHasSpectrum = true;
                                for (int i = 0; i < BandCount; i++) latestBands[i] = smoothBands[i];
                            }
                        }

                        // Quickly switch when default device changes or another active output starts playing.
                        if (now - silentSince >= 1.5 && now - lastSwitchCheck >= 1.5) {
                            lastSwitchCheck = now;
                            if (ShouldRebindDuringSilence(enumerator, boundId)) {
                                try { if (client != null) client.Stop(); } catch { }
                                SafeRelease(ref capture);
                                SafeRelease(ref client);
                                SafeRelease(ref device);
                                boundId = null;
                                lastPacketTime = 0;
                                lastSilenceRefresh = now;
                                continue;
                            }
                        }

                        // Periodically re-bind default endpoint during long silence (hot-plug fails immediately via hr < 0).
                        if (now - lastSilenceRefresh >= 20.0) {
                            try { if (client != null) client.Stop(); } catch { }
                            SafeRelease(ref capture);
                            SafeRelease(ref client);
                            SafeRelease(ref device);
                            boundId = null;
                            lastPacketTime = 0;
                            lastSilenceRefresh = now;
                        }

                        if (disposed) break;
                        wake.WaitOne((now - silentSince >= 2.5) ? 35 : 12);
                    } else if (meter != null) {
                        float p = 0f;
                        int hr = -1;
                        try { hr = meter.GetPeakValue(out p); } catch { hr = -1; }
                        if (hr != 0) {
                            ClearSnapshot();
                            SafeRelease(ref meter);
                            SafeRelease(ref device);
                            boundId = null;
                            nextRetry = now + 1.5;
                            if (disposed) break;
                            wake.WaitOne(200);
                            continue;
                        }
                        float pc = Clamp01(p);
                        lock (snapGate) {
                            latestPeak = pc;
                            latestBass = pc;
                            latestHasSpectrum = false;
                            for (int i = 0; i < BandCount; i++) latestBands[i] = pc;
                        }
                        if (pc > .003f) {
                            silentSince = lastSilenceRefresh = now;
                        } else if (now - silentSince >= 1.5 && now - lastSwitchCheck >= 1.5) {
                            lastSwitchCheck = now;
                            if (ShouldRebindDuringSilence(enumerator, boundId)) {
                                SafeRelease(ref meter);
                                SafeRelease(ref device);
                                boundId = null;
                                lastSilenceRefresh = now;
                                continue;
                            }
                        }
                        if (pc < .002f && now - lastSilenceRefresh >= 5.0) {
                            SafeRelease(ref meter);
                            SafeRelease(ref device);
                            boundId = null;
                            lastSilenceRefresh = now;
                        }
                        if (disposed) break;
                        wake.WaitOne(18);
                    }
                }
            } catch (ObjectDisposedException) {
            } finally {
                if (client != null) { try { client.Stop(); } catch { } }
                SafeRelease(ref capture);
                SafeRelease(ref client);
                SafeRelease(ref meter);
                SafeRelease(ref device);
                SafeRelease(ref enumerator);
            }
        }

        public void Dispose()
        {
            disposed = true;
            enabled = false;
            ClearSnapshot();
            try { wake.Set(); } catch { }
            bool exited = true;
            try { if (worker != null && worker.IsAlive) exited = worker.Join(350); } catch { exited = false; }
            if (exited) {
                try { wake.Dispose(); } catch { }
            }
        }
    }

    // Pure, unit-testable musical beat & PLL groove detector + vibing pet presentation motion.
    sealed partial class Motion
    {
        float musicInputPeak, musicBassInput, musicSpecFluxInput;
        bool musicHasSpectrum;
        readonly float[] musicBands = new float[16];
        readonly float[] musicPrevBands = new float[16];
        double musicFast, musicSlow, musicBassFast, musicBassSlow, musicFluxFast, musicFluxSlow, musicActiveTime, musicQuietTime, musicRawQuiet;
        double musicEnergy, musicBeatPulse, musicHaloPulse, musicPhase, musicBeatPeriod = .52, musicSinceBeat = 1.0;
        double musicNotePhase, musicStage, musicTapBlend, musicRhythmConf;
        readonly float[] musicRippleAge = { -1f, -1f, -1f, -1f };
        readonly int[] musicRippleColor = new int[4];
        int musicBeatCount, musicRippleCursor;

        public float MusicEnergy { get { return (float)musicEnergy; } }
        public float MusicStage { get { return (float)musicStage; } }
        public bool MusicListening { get { return musicActiveTime >= .55 || musicEnergy > .08; } }
        public float MusicBeatPulse { get { return (float)musicBeatPulse; } }
        public float MusicHaloPulse { get { return (float)musicHaloPulse; } }
        public float MusicPhase { get { return (float)musicPhase; } }
        public float MusicNotePhase { get { return (float)musicNotePhase; } }
        public int MusicBeatCount { get { return musicBeatCount; } }
        internal int MusicRippleCount { get { return musicRippleAge.Length; } }
        internal float GetMusicRippleAge(int i) { return musicRippleAge[i]; }
        internal int GetMusicRippleColor(int i) { return musicRippleColor[i]; }
        internal float GetMusicBand(int i) { return (i >= 0 && i < musicBands.Length) ? musicBands[i] : 0f; }

        public void SetAudioPeak(float peak)
        {
            if (float.IsNaN(peak) || float.IsInfinity(peak) || peak < 0f) peak = 0f;
            else if (peak > 1f) peak = 1f;
            musicInputPeak = peak;
            musicBassInput = peak;
            musicSpecFluxInput = 0f;
            musicHasSpectrum = false;
        }

        public void SetAudioFrame(float peak, float bass, float[] bands16)
        {
            if (float.IsNaN(peak) || float.IsInfinity(peak) || peak < 0f) peak = 0f;
            else if (peak > 1f) peak = 1f;
            if (float.IsNaN(bass) || float.IsInfinity(bass) || bass < 0f) bass = 0f;
            else if (bass > 1f) bass = 1f;
            musicInputPeak = peak;
            musicBassInput = bass;
            musicHasSpectrum = bands16 != null && bands16.Length >= 16;
            if (musicHasSpectrum) {
                float fluxSum = 0f;
                for (int i = 0; i < 12; i++) {
                    float v = bands16[i];
                    if (float.IsNaN(v) || float.IsInfinity(v) || v < 0f) v = 0f;
                    else if (v > 1f) v = 1f;
                    float diff = v - musicPrevBands[i];
                    if (diff > 0f) fluxSum += diff * (i < 6 ? 1.25f : 0.90f);
                    musicPrevBands[i] = v;
                }
                musicSpecFluxInput = Math.Min(1f, fluxSum * 0.42f);
                for (int i = 0; i < 16; i++) {
                    float v = bands16[i];
                    if (float.IsNaN(v) || float.IsInfinity(v) || v < 0f) v = 0f;
                    else if (v > 1f) v = 1f;
                    musicBands[i] += (v - musicBands[i]) * (v > musicBands[i] ? .62f : .26f);
                }
            } else {
                musicSpecFluxInput = 0f;
            }
        }

        void ClearMusicRhythm()
        {
            musicInputPeak = musicBassInput = musicSpecFluxInput = 0f;
            musicHasSpectrum = false;
            musicFast = musicSlow = musicBassFast = musicBassSlow = musicFluxFast = musicFluxSlow = musicActiveTime = musicQuietTime = musicRawQuiet = 0;
            musicEnergy = musicBeatPulse = musicHaloPulse = musicPhase = musicNotePhase = 0;
            musicStage = musicTapBlend = musicRhythmConf = 0;
            musicBeatPeriod = .52;
            musicSinceBeat = 1.0;
            musicBeatCount = 0;
            musicRippleCursor = 0;
            for (int i = 0; i < musicRippleAge.Length; i++) { musicRippleAge[i] = -1f; musicRippleColor[i] = 0; }
            for (int i = 0; i < musicBands.Length; i++) { musicBands[i] = 0f; musicPrevBands[i] = 0f; }
        }

        void UpdateMusicRhythm(double dt)
        {
            double subDt = Math.Min(.033, Math.Max(.001, dt));
            double peak = musicInputPeak;
            double bassSrc = musicHasSpectrum ? musicBassInput : peak;

            // Broadband loudness envelope for presence/silence detection
            double fastTau = peak > musicFast ? .022 : .11;
            double slowTau = peak < .012 ? .18 : .45;
            musicFast += (peak - musicFast) * (1 - Math.Exp(-subDt / fastTau));
            musicSlow += (peak - musicSlow) * (1 - Math.Exp(-subDt / slowTau));

            // Dedicated kick/sub-bass transient envelope (35 - 160 Hz when WASAPI loopback FFT is active)
            double bFastTau = bassSrc > musicBassFast ? .015 : .075;
            double bSlowTau = bassSrc < .012 ? .16 : .35;
            musicBassFast += (bassSrc - musicBassFast) * (1 - Math.Exp(-subDt / bFastTau));
            musicBassSlow += (bassSrc - musicBassSlow) * (1 - Math.Exp(-subDt / bSlowTau));

            // Multi-band spectral flux envelope for vocals, piano, guitar, and midrange-driven tracks
            double fFastTau = musicSpecFluxInput > musicFluxFast ? .018 : .085;
            musicFluxFast += (musicSpecFluxInput - musicFluxFast) * (1 - Math.Exp(-subDt / fFastTau));
            musicFluxSlow += (musicSpecFluxInput - musicFluxSlow) * (1 - Math.Exp(-subDt / .36));
            double specFlux = musicHasSpectrum ? Math.Max(0, musicFluxFast - musicFluxSlow * 1.15) : 0;

            double loudNow = musicHasSpectrum ? Math.Max(peak, Math.Max(bassSrc, musicSpecFluxInput)) : peak;
            if (loudNow > .010) musicRawQuiet = 0;
            else musicRawQuiet += subDt;
            bool audible = musicRawQuiet < .10 &&
                (musicSlow > .010 || musicFast > .018 || (musicHasSpectrum && (musicBassFast > .022 || musicFluxFast > .022)));
            if (audible) {
                musicActiveTime = Math.Min(4.0, musicActiveTime + subDt);
                musicQuietTime = 0;
            } else {
                musicQuietTime += subDt;
                musicActiveTime = Math.Max(0, musicActiveTime - subDt * 2.6);
            }

            // Require sustained audio (>= 0.55s) so short OS notification dings or clicks never trigger dancing.
            // Allow Activity.Turn so transitioning into Sit at ~1.35s never flashes the lights off and back on.
            // Strictly block FullscreenQuiet so watching movies/PPT never spawns disco lights in the corner.
            // Allow hovering Play/Pause buttons or resting over a slider (only block while actively dragging a slider).
            bool eligible = !fullscreenQuiet && !Stunned && !Pulling && !iconDrag && iconTumble <= 0 &&
                rolling <= 0 && dodging <= 0 && !striking && !petActive && !Sleeping && !sliderDragging &&
                (!Living || activity == Activity.Turn || activity == Activity.Sit || activity == Activity.Watch);

            double moveDamp = 1.0 - Smooth((moveWeight - .18) / .45);
            double sustained = Smooth((musicActiveTime - .55) / .45);
            double loudScale = Smooth((Math.Max(musicSlow, musicFast * .75) - .010) / .14);
            double targetEnergy = (eligible && musicQuietTime < .25)
                ? sustained * (.35 + .65 * loudScale) * moveDamp
                : 0;
            double eTau = targetEnergy > musicEnergy ? .22 : .20;
            musicEnergy += (targetEnergy - musicEnergy) * (1 - Math.Exp(-subDt / eTau));
            if (musicEnergy < .004 && targetEnergy == 0) musicEnergy = 0;

            musicSinceBeat += subDt;
            double sat = Smooth((musicBassSlow - .55) / .35);
            double bassMult = musicHasSpectrum ? (1.12 - .07 * sat) : 1.06;
            double bassFlux = Math.Max(0, musicBassFast - musicBassSlow * bassMult);
            double bassThresh = musicHasSpectrum
                ? Math.Max(.022, musicBassSlow * .11 * (1.0 - .48 * sat))
                : Math.Max(.032, musicBassSlow * .09 * (1.0 - .35 * sat));
            double specThresh = Math.Max(.024, musicFluxSlow * .16);
            bool beatHit = bassFlux > bassThresh || (musicHasSpectrum && specFlux > specThresh);
            double hitStrength = Math.Max(bassFlux, specFlux * 1.15);

            if (audible && beatHit && musicSinceBeat >= .24) {
                bool validInterval = musicSinceBeat >= .26 && musicSinceBeat <= 1.25;
                bool steadyTempo = validInterval && musicBeatCount >= 1 &&
                    Math.Abs(musicSinceBeat - musicBeatPeriod) <= musicBeatPeriod * .38;
                if (validInterval) {
                    musicBeatPeriod += (musicSinceBeat - musicBeatPeriod) * .30;
                    musicBeatPeriod = ClampD(musicBeatPeriod, .30, .88);
                }
                musicSinceBeat = 0;
                // Only award rhythm confidence after the initial step-on transient settles (never on flat audio start!).
                if (musicActiveTime >= .28)
                    musicRhythmConf = Math.Min(1.0, musicRhythmConf + (steadyTempo ? .48 : .26));
                musicBeatPulse = Math.Min(1.0, .72 + hitStrength * 2.5);
                if (musicEnergy > .15) {
                    musicBeatCount++;
                    // PLL phase-lock: snap alternating groove peak cleanly onto every real detected kick!
                    double targetPhase = (musicBeatCount & 1) == 1 ? Math.PI * .5 : Math.PI * 1.5;
                    musicPhase += AngleDelta(targetPhase, musicPhase) * .65;
                    if (musicStage > .08) {
                        musicRippleAge[musicRippleCursor] = 0f;
                        musicRippleColor[musicRippleCursor] = musicBeatCount % 3;
                        musicRippleCursor = (musicRippleCursor + 1) & 3;
                    }
                }
            } else {
                musicBeatPulse *= Math.Exp(-subDt / .095);
                if (musicBeatPulse < .003) musicBeatPulse = 0;
                if (musicSinceBeat > 1.45 || !audible)
                    musicRhythmConf = Math.Max(0.0, musicRhythmConf - subDt * .28);
            }

            // Direct bass/flux-driven halo response (instant tight visual punch on kick or vocal transients)
            musicHaloPulse = Math.Min(1.0, Math.Max(musicBeatPulse, hitStrength * 2.2));

            bool idleForStage = Resting || activity == Activity.Turn || activity == Activity.Sit ||
                activity == Activity.Watch || winPerchStage == WindowPerchStage.Perched;
            double rhythmGate = Smooth((musicRhythmConf - .22) / .28);
            double targetStage = (eligible && musicQuietTime < .25 && idleForStage)
                ? Smooth((musicActiveTime - 1.45) / .65) * Math.Min(1.0, musicEnergy * 1.25) * rhythmGate
                : 0.0;
            musicStage += (targetStage - musicStage) * (1 - Math.Exp(-subDt / (targetStage > musicStage ? .32 : .18)));
            if (musicStage < .004 && targetStage == 0) musicStage = 0;

            double targetTap = (musicStage > .55 && musicActiveTime >= 3.4 && winPerchStage != WindowPerchStage.Perched)
                ? Smooth((musicActiveTime - 3.4) / .45) * musicStage
                : 0.0;
            musicTapBlend += (targetTap - musicTapBlend) * (1 - Math.Exp(-subDt / .18));
            if (musicTapBlend < .004 && targetTap == 0) musicTapBlend = 0;

            for (int i = 0; i < musicRippleAge.Length; i++) {
                if (musicRippleAge[i] >= 0f) {
                    musicRippleAge[i] += (float)subDt;
                    if (musicRippleAge[i] >= .72f) musicRippleAge[i] = -1f;
                }
            }

            if (musicEnergy > .01) {
                musicPhase += subDt * Math.PI / Math.Max(.30, musicBeatPeriod);
                if (musicPhase > Math.PI * 200) musicPhase -= Math.PI * 200;
                musicNotePhase += subDt * (.95 + .45 * musicEnergy);
                if (musicNotePhase > 1000) musicNotePhase -= 1000;
            }

            // Scalar fallback / unit tests: synthesize phase-locked (1.0x!) symmetric spectrum heights
            if (!musicHasSpectrum) {
                for (int i = 0; i < 16; i++) {
                    float norm = Math.Abs((i - 7.5f) / 7.5f); // 0 = bass center, 1 = treble edges
                    float wave = .35f + .65f * (float)Math.Abs(Math.Sin(musicPhase - norm * 1.35f));
                    float v = (float)(musicEnergy * (.26 + .32 * wave) + musicHaloPulse * (.62 - .30 * norm));
                    if (v > 1f) v = 1f;
                    musicBands[i] += (v - musicBands[i]) * (v > musicBands[i] ? .62f : .26f);
                }
            }
        }

        // Overlay rhythmic head bobbing, full-body elastic bounce, alternating beat tilt, ear pops,
        // and refined idle species flourishes (gentle front-paw toe tap / hamster call / dog smile / rabbit ear wave).
        void ApplyMusicRhythmPose(float mask, ref Joint expression)
        {
            if (musicEnergy < .015 || petLevel > .15 || headShakeAge >= 0) return;
            float mw = (float)Smooth(musicEnergy) * mask;
            if (mw <= .01f) return;

            float stageW = (float)Smooth(musicStage) * mask;
            float tapW = (float)Smooth(musicTapBlend) * mask;
            float beat = (float)musicBeatPulse * mw;
            float groove = (float)Math.Sin(musicPhase);
            float bounce = (float)(Math.Sin(musicPhase) * Math.Sin(musicPhase));

            // Crisp head nod + stage-scaled torso elastic bounce (leaving planted paws 100% locked!).
            float dyPelvis = -(0.65f * beat + .45f * bounce) * stageW;
            float dyMid = -(1.1f * beat + .60f * bounce) * stageW;
            float dyChest = -(0.85f * beat + .35f * bounce * mw) - (0.75f * beat + .40f * bounce) * stageW;
            float dyHead = -(2.3f * beat + .95f * bounce * mw) - (1.1f * beat + .45f * bounce) * stageW;
            float dyNeck = dyHead * .72f;
            displayed[0].Y += dyPelvis;
            displayed[1].Y += dyMid;
            displayed[2].Y += dyChest;
            displayed[3].Y += dyNeck;
            displayed[4].Y += dyHead;
            for (int n = 0; n < 4; n++) {
                int k = 8 + n * 5;
                float dy = n < 2 ? dyChest : dyPelvis;
                displayed[k].Y += dy;
                displayed[k + 1].Y += dy * (n < 2 ? .42f : .48f);
            }
            if (Math.Abs(dyPelvis) > .001f) {
                for (int k = TailBase; k <= TailTip; k++)
                    displayed[k].Y += dyPelvis;
            }

            Joint rightAxis = new Joint((float)Math.Cos(yaw), 0f, -(float)Math.Sin(yaw));
            Joint fwdAxis = new Joint((float)Math.Sin(yaw), 0f, (float)Math.Cos(yaw));

            // Subtle rhythmic lateral sway in full Live Stage mode.
            if (stageW > .01f) {
                Joint sw = rightAxis * (groove * 2.1f * stageW);
                displayed[1] += sw * .45f;
                displayed[2] += sw * .78f;
                displayed[3] += sw * .92f;
                displayed[4] += sw;
            }

            // Alternating left-right vibing head tilt around gaze axis (rigid orthogonal skull frame!).
            float roll = groove * (.155f * mw + .035f * stageW);
            float rc = (float)Math.Cos(roll), rs = (float)Math.Sin(roll);
            Joint h5 = displayed[5], h6 = displayed[6];
            displayed[5] = h5 * rc + h6 * rs;
            displayed[6] = h6 * rc - h5 * rs;

            // Crisp beat ear bounce around fixed ear roots + species-specific flourishes.
            float earPop = beat * .19f * breed.EarLiveliness;
            displayed[EarStart].X += earPop;
            displayed[EarStart + 1].X += earPop;
            displayed[EarStart].Y += earPop * .45f + Math.Max(0, groove) * .08f * mw;
            displayed[EarStart + 1].Y += earPop * .45f + Math.Max(0, -groove) * .08f * mw;

            if (breed.Kind == AnimalKind.Cat && tapW > .01f) {
                // Soft, natural alternating toe-tap with subtle counter-leaning torso shift (zero stiff leg yank!).
                int leg = musicBeatCount & 1;
                float sideSign = leg == 0 ? 1f : -1f;
                int k = 8 + leg * 5;
                float lift = (float)musicBeatPulse * 3.4f * tapW;
                displayed[k + 1] += new Joint(0, lift * .35f, 0) + fwdAxis * (lift * .20f);
                displayed[k + 2] += new Joint(0, lift * .82f, 0) + fwdAxis * (lift * .32f);
                displayed[k + 3] += new Joint(0, lift, 0) + fwdAxis * (lift * .36f);
                Joint counter = rightAxis * (-sideSign * .9f * tapW * (float)musicBeatPulse);
                displayed[1] += counter * .4f;
                displayed[2] += counter * .8f;
                displayed[3] += counter * .7f;
                displayed[4] += counter * .5f;
            } else if (breed.Kind == AnimalKind.Dog && stageW > .01f) {
                displayed[EarStart].Y += groove * .16f * stageW;
                displayed[EarStart + 1].Y -= groove * .16f * stageW;
                expression.Y = Math.Max(expression.Y, .24f * beat * stageW);
            } else if (breed.Kind == AnimalKind.Hamster && tapW > .01f) {
                for (int leg = 0; leg < 2; leg++) {
                    int k = 8 + leg * 5;
                    float wave = (float)(Math.Sin(musicPhase + leg * Math.PI) * 1.4f * tapW);
                    displayed[k + 2] += new Joint(0, 3.2f * tapW, 0) + rightAxis * wave;
                    displayed[k + 3] += new Joint(0, 4.4f * tapW, 0) + rightAxis * (wave * 1.3f);
                }
            } else if (breed.Kind == AnimalKind.Rabbit && stageW > .01f) {
                displayed[EarStart].Y += groove * .22f * stageW;
                displayed[EarStart + 1].Y -= groove * .22f * stageW;
            }

            // Content vibing smile (warmer during full stage).
            expression.X = Math.Max(expression.X, .28f * mw + .14f * stageW);
        }
    }
}
