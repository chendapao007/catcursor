using System;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace CatCursorLite
{
    // View-space orientation (+X right, +Y down, +Z toward viewer), squash/stretch,
    // trailing yarn end and monotonic revision for the live yarn-ball cursor.
    struct ToyState
    {
        public float M00, M01, M02;
        public float M10, M11, M12;
        public float M20, M21, M22;
        public float SquashX, SquashY, SquashAngle;
        public float TailAngle, TailWave, TailCurl;
        public int Revision;

        public static ToyState Identity()
        {
            return new ToyState {
                M00 = 1, M11 = 1, M22 = 1,
                SquashX = 1, SquashY = 1,
                TailAngle = 0.78f, TailCurl = 1
            };
        }

        public static ToyState FromAxisAngle(float ax, float ay, float az, float angle)
        {
            float len = (float)Math.Sqrt(ax * ax + ay * ay + az * az);
            if (len < 1e-6f || Math.Abs(angle) < 1e-7f) return Identity();
            float x = ax / len, y = ay / len, z = az / len;
            float c = (float)Math.Cos(angle), s = (float)Math.Sin(angle), t = 1 - c;
            return new ToyState {
                M00 = t * x * x + c,     M01 = t * x * y - s * z, M02 = t * x * z + s * y,
                M10 = t * x * y + s * z, M11 = t * y * y + c,     M12 = t * y * z - s * x,
                M20 = t * x * z - s * y, M21 = t * y * z + s * x, M22 = t * z * z + c,
                SquashX = 1, SquashY = 1, TailAngle = 0.78f, TailCurl = 1
            };
        }

        public static ToyState Multiply(ToyState a, ToyState b)
        {
            ToyState r = b;
            r.M00 = a.M00 * b.M00 + a.M01 * b.M10 + a.M02 * b.M20;
            r.M01 = a.M00 * b.M01 + a.M01 * b.M11 + a.M02 * b.M21;
            r.M02 = a.M00 * b.M02 + a.M01 * b.M12 + a.M02 * b.M22;
            r.M10 = a.M10 * b.M00 + a.M11 * b.M10 + a.M12 * b.M20;
            r.M11 = a.M10 * b.M01 + a.M11 * b.M11 + a.M12 * b.M21;
            r.M12 = a.M10 * b.M02 + a.M11 * b.M12 + a.M12 * b.M22;
            r.M20 = a.M20 * b.M00 + a.M21 * b.M10 + a.M22 * b.M20;
            r.M21 = a.M20 * b.M01 + a.M21 * b.M11 + a.M22 * b.M21;
            r.M22 = a.M20 * b.M02 + a.M21 * b.M12 + a.M22 * b.M22;
            return r;
        }

        public void Orthonormalize()
        {
            float x0 = M00, y0 = M10, z0 = M20;
            float l0 = (float)Math.Sqrt(x0 * x0 + y0 * y0 + z0 * z0);
            if (l0 < 1e-6f) { M00 = 1; M10 = 0; M20 = 0; M01 = 0; M11 = 1; M21 = 0; M02 = 0; M12 = 0; M22 = 1; return; }
            x0 /= l0; y0 /= l0; z0 /= l0;
            float x1 = M01, y1 = M11, z1 = M21;
            float dot = x0 * x1 + y0 * y1 + z0 * z1;
            x1 -= dot * x0; y1 -= dot * y0; z1 -= dot * z0;
            float l1 = (float)Math.Sqrt(x1 * x1 + y1 * y1 + z1 * z1);
            if (l1 < 1e-6f) { M00 = 1; M10 = 0; M20 = 0; M01 = 0; M11 = 1; M21 = 0; M02 = 0; M12 = 0; M22 = 1; return; }
            x1 /= l1; y1 /= l1; z1 /= l1;
            // Right-handed cross product keeps det(M) == +1.
            M00 = x0; M10 = y0; M20 = z0;
            M01 = x1; M11 = y1; M21 = z1;
            M02 = y0 * z1 - z0 * y1;
            M12 = z0 * x1 - x0 * z1;
            M22 = x0 * y1 - y0 * x1;
        }

        public void Transform(float x, float y, float z, out float ox, out float oy, out float oz)
        {
            ox = M00 * x + M01 * y + M02 * z;
            oy = M10 * x + M11 * y + M12 * z;
            oz = M20 * x + M21 * y + M22 * z;
        }
    }

    // The ball is a temporary layer over the user's current cursors. Keep
    // private copies so either the black-cat theme or a custom scheme returns
    // with its original hotspots. Never put a window over the mouse.
    sealed class YarnCursor : IDisposable
    {
        struct Vec3
        {
            public float X, Y, Z;
            public Vec3(float x, float y, float z) { X = x; Y = y; Z = z; }
            public Vec3 Normalized()
            {
                float l = (float)Math.Sqrt(X * X + Y * Y + Z * Z);
                return l < 1e-6f ? new Vec3(0, 0, 1) : new Vec3(X / l, Y / l, Z / l);
            }
            public static Vec3 Cross(Vec3 a, Vec3 b)
            {
                return new Vec3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
            }
            public static Vec3 Transform(ToyState m, Vec3 v)
            {
                float ox, oy, oz;
                m.Transform(v.X, v.Y, v.Z, out ox, out oy, out oz);
                return new Vec3(ox, oy, oz);
            }
        }

        sealed class Band
        {
            public readonly Vec3 Normal, U, V;
            public readonly float[] Grooves;
            public readonly SKColor Fill;

            public Band(Vec3 normal, float[] grooves, SKColor fill)
            {
                Normal = normal.Normalized();
                Vec3 refAxis = Math.Abs(Normal.Z) < 0.85f ? new Vec3(0, 0, 1) : new Vec3(1, 0, 0);
                U = Vec3.Cross(refAxis, Normal).Normalized();
                V = Vec3.Cross(Normal, U).Normalized();
                Grooves = grooves;
                Fill = fill;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct CursorState
        {
            public int size, flags;
            public IntPtr cursor;
            public Native.POINT position;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct BitmapInfo
        {
            public uint size;
            public int width, height;
            public ushort planes, depth;
            public uint compression, imageSize;
            public int xppm, yppm;
            public uint used, important;
        }

        [DllImport("user32.dll")] static extern IntPtr LoadCursor(IntPtr module, IntPtr id);
        [DllImport("user32.dll")] static extern IntPtr CopyImage(IntPtr image, uint type, int x, int y, uint flags);
        [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CursorState state);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll")] static extern IntPtr CreateIconIndirect(ref CatCursor.Info info);
        [DllImport("gdi32.dll")] static extern IntPtr CreateBitmap(int w, int h, uint planes, uint depth, byte[] bits);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, uint usage,
            out IntPtr bits, IntPtr section, uint offset);

        const uint ImageCursor = 2;
        const float BallRadius = 11.4f;
        const float TwoPi = (float)(Math.PI * 2);

        struct YarnPalette
        {
            public string Key;
            public SKColor Base, Band0, Band1, Band2, Ink, Highlight, Specular;

            public YarnPalette(string key, uint baseRgb, uint b0, uint b1, uint b2, uint ink, uint hi, uint spec)
            {
                Key = key;
                Base = Rgb(baseRgb); Band0 = Rgb(b0); Band1 = Rgb(b1); Band2 = Rgb(b2);
                Ink = Rgb(ink); Highlight = Rgb(hi, 240); Specular = Rgb(spec);
            }

            static SKColor Rgb(uint v, byte a = 255)
            {
                return new SKColor((byte)((v >> 16) & 0xFF), (byte)((v >> 8) & 0xFF), (byte)(v & 0xFF), a);
            }
        }

        static readonly YarnPalette[] Palettes = {
            // Black: classic warm gold yarn (100% preserved baseline)
            new YarnPalette("black",   0xFFBD39, 0xF6B028, 0xFFBD36, 0xFFC644, 0x100F12, 0xFFF0B3, 0xFFF8D9),
            // Orange: fresh citrus-leaf green yarn popping against tangerine fur
            new YarnPalette("orange",  0x6CCB5E, 0x56B548, 0x6CCB5E, 0x86DF78, 0x1F3E1A, 0xC8F7BE, 0xE8FDE2),
            // British: royal amber-gold yarn with slate-navy grooves
            new YarnPalette("british", 0xFFC456, 0xECAA36, 0xFFC456, 0xFFD57A, 0x243044, 0xFFF1C2, 0xFFF9E4),
            // Siamese: electric ice-blue yarn with seal-brown grooves
            new YarnPalette("siamese", 0x74DCFF, 0x52C4EE, 0x74DCFF, 0x9CE8FF, 0x3B2827, 0xCFF4FF, 0xEDFBFF),
            // Ragdoll: dreamy rose-pink yarn with soft cocoa grooves
            new YarnPalette("ragdoll", 0xF599AF, 0xE37C95, 0xF599AF, 0xFFB8C9, 0x4E3D40, 0xFFD9E3, 0xFFF0F4),
            // Silver: crisp mint-emerald yarn with charcoal grooves
            new YarnPalette("silver",  0x92D262, 0x7AB84C, 0x92D262, 0xADE282, 0x28333B, 0xD6F5BC, 0xEEFCE2),
            // Calico: warm Japanese coral-red yarn with deep ink grooves
            new YarnPalette("calico",  0xF27E72, 0xDC6256, 0xF27E72, 0xFF9E94, 0x322026, 0xFFD2CC, 0xFFEDE9),
            // Tuxedo: champagne gold-cream yarn with midnight tuxedo grooves
            new YarnPalette("tuxedo",  0xFFE078, 0xF2CA52, 0xFFE078, 0xFFEC9E, 0x1C1A28, 0xFFF7D4, 0xFFFDF0)
        };

        static YarnPalette ResolvePalette(string coat)
        {
            if (!string.IsNullOrEmpty(coat)) {
                for (int i = 0; i < Palettes.Length; i++)
                    if (Palettes[i].Key == coat) return Palettes[i];
            }
            return Palettes[0];
        }

        static readonly Band[] Bands = CreateBands();
        YarnPalette palette = Palettes[0];

        public void SetCoat(string coat)
        {
            palette = ResolvePalette(coat);
        }

        static Band[] CreateBands()
        {
            Vec3 n2 = new Vec3(0.42f, 0.84f, 0.34f).Normalized();
            Vec3 n1 = new Vec3(-0.82f, 0.32f, 0.47f).Normalized();
            Vec3 n0 = Vec3.Cross(n1, n2).Normalized();
            return new Band[] {
                new Band(n0, new float[] { -0.42f, 0f, 0.42f }, new SKColor(246, 176, 40)),
                new Band(n1, new float[] { -0.48f, -0.16f, 0.16f, 0.48f }, new SKColor(255, 189, 54)),
                new Band(n2, new float[] { -0.46f, -0.15f, 0.15f, 0.46f }, new SKColor(255, 198, 68))
            };
        }

        readonly IntPtr[] saved = new IntPtr[CatCursor.Theme.Length];
        readonly int[] slotRevision = new int[CatCursor.Theme.Length];
        readonly Func<IntPtr, uint, bool> replace;
        readonly Func<uint> currentSlot;
        int installed;
        bool requested, disposed;

        // Reusable per-instance drawing surface and bottom-up GDI staging buffers.
        int surfaceSide;
        SKBitmap surface;
        SKCanvas canvas;
        IntPtr dibBitmap, dibPixels, maskBitmap;
        byte[] rowBuffer;
        readonly SKPath ballPath = new SKPath();
        readonly SKPath tailPath = new SKPath();
        readonly SKPath bandPath = new SKPath();
        readonly SKPath linePath = new SKPath();
        readonly SKPaint paint = new SKPaint { IsAntialias = true };
        readonly SKPaint shadePaint = new SKPaint { IsAntialias = true };
        SKShader shadeShader;

        public YarnCursor() : this(Native.SetSystemCursor, ActiveSlot) {}
        internal YarnCursor(Func<IntPtr, uint, bool> replaceSlot) : this(replaceSlot, ActiveSlot) {}
        internal YarnCursor(Func<IntPtr, uint, bool> replaceSlot, Func<uint> activeSlot)
        {
            replace = replaceSlot;
            currentSlot = activeSlot;
        }

        static uint ActiveSlot()
        {
            CursorState state = new CursorState { size = Marshal.SizeOf(typeof(CursorState)) };
            if (!GetCursorInfo(ref state) || state.cursor == IntPtr.Zero || state.flags != 1) return 0;
            for (int i = 0; i < CatCursor.Theme.Length; i++) {
                uint id = CatCursor.Theme[i];
                if (state.cursor == LoadCursor(IntPtr.Zero, (IntPtr)id)) return id;
            }
            return 0;
        }

        static int DefaultSide()
        {
            int metric = GetSystemMetrics(13); // SM_CXCURSOR
            return Math.Max(40, Math.Min(160, (metric * 5 / 8) * 2));
        }

        static float Clamp(float v, float lo, float hi)
        {
            return v < lo ? lo : (v > hi ? hi : v);
        }

        static float WrapAngle(float a)
        {
            while (a > Math.PI) a -= TwoPi;
            while (a <= -Math.PI) a += TwoPi;
            return a;
        }

        static void PointOnCircle(Vec3 n, Vec3 u, Vec3 v, float s, float theta, out float x, out float y)
        {
            float rc = (float)Math.Sqrt(Math.Max(0, 1 - s * s));
            float c = (float)Math.Cos(theta), sn = (float)Math.Sin(theta);
            x = (n.X * s + rc * (c * u.X + sn * v.X)) * BallRadius;
            y = (n.Y * s + rc * (c * u.Y + sn * v.Y)) * BallRadius;
        }

        // Compute front-hemisphere parameter interval [start, end] for latitude s.
        // Returns 0 = hidden, 1 = partial arc, 2 = full ellipse.
        static int VisibleArc(Vec3 n, Vec3 u, Vec3 v, float s, out float start, out float end)
        {
            float rc = (float)Math.Sqrt(Math.Max(0, 1 - s * s));
            float amp = rc * (float)Math.Sqrt(u.Z * u.Z + v.Z * v.Z);
            float rhs = -s * n.Z;
            if (amp < 1e-5f) {
                start = 0; end = TwoPi;
                return rhs <= 0 ? 2 : 0;
            }
            float ratio = rhs / amp;
            if (ratio >= 1) { start = end = 0; return 0; }
            if (ratio <= -1) { start = 0; end = TwoPi; return 2; }
            float phi = (float)Math.Atan2(v.Z, u.Z);
            float half = (float)Math.Acos(ratio);
            start = phi - half;
            end = phi + half;
            return 1;
        }

        static void AppendArc(SKPath path, Vec3 n, Vec3 u, Vec3 v, float s, float a0, float a1, bool moveFirst)
        {
            float span = Math.Abs(a1 - a0);
            int steps = Math.Max(8, (int)Math.Ceiling(span / 0.14f));
            for (int i = 0; i <= steps; i++) {
                float theta = a0 + (a1 - a0) * i / steps;
                float x, y;
                PointOnCircle(n, u, v, s, theta, out x, out y);
                if (i == 0 && moveFirst) path.MoveTo(x, y);
                else path.LineTo(x, y);
            }
        }

        static void AppendSilArc(SKPath path, float a0, float a1)
        {
            float delta = WrapAngle(a1 - a0);
            int steps = Math.Max(4, (int)Math.Ceiling(Math.Abs(delta) / 0.14f));
            for (int i = 1; i <= steps; i++) {
                float a = a0 + delta * i / steps;
                path.LineTo((float)Math.Cos(a) * BallRadius, (float)Math.Sin(a) * BallRadius);
            }
        }

        static void AppendFullEllipse(SKPath path, Vec3 n, Vec3 u, Vec3 v, float s)
        {
            float rc = (float)Math.Sqrt(Math.Max(0, 1 - s * s));
            if (rc < 1e-3f) return;
            AppendArc(path, n, u, v, s, 0, TwoPi, true);
            path.Close();
        }

        // Order the partial arc endpoints so it begins at the silhouette angle closest to targetAngle.
        static void OrientedArcBounds(Vec3 n, Vec3 u, Vec3 v, float s, float start, float end, float targetAngle,
            out float fromTheta, out float toTheta, out float fromSil, out float toSil)
        {
            float sx, sy, ex, ey;
            PointOnCircle(n, u, v, s, start, out sx, out sy);
            PointOnCircle(n, u, v, s, end, out ex, out ey);
            float sa = (float)Math.Atan2(sy, sx);
            float ea = (float)Math.Atan2(ey, ex);
            if (Math.Abs(WrapAngle(sa - targetAngle)) <= Math.Abs(WrapAngle(ea - targetAngle))) {
                fromTheta = start; toTheta = end;
                fromSil = sa; toSil = ea;
            } else {
                fromTheta = end; toTheta = start;
                fromSil = ea; toSil = sa;
            }
        }

        static void AppendSilArcVia(SKPath path, float a0, float a1, float midAngle)
        {
            // Travel from a0 to a1 around the silhouette passing through midAngle.
            float d01 = a1 - a0;
            while (d01 < 0) d01 += TwoPi;
            float d0m = midAngle - a0;
            while (d0m < 0) d0m += TwoPi;
            float span = d0m <= d01 ? d01 : d01 - TwoPi;
            int steps = Math.Max(6, (int)Math.Ceiling(Math.Abs(span) / 0.14f));
            for (int i = 1; i <= steps; i++) {
                float a = a0 + span * i / steps;
                path.LineTo((float)Math.Cos(a) * BallRadius, (float)Math.Sin(a) * BallRadius);
            }
        }

        // Build an exact closed 2D path covering the visible hemisphere slice s0 <= p.N <= s1.
        static bool BuildBandMask(SKPath path, Vec3 n, Vec3 u, Vec3 v, float s0, float s1)
        {
            path.Rewind();
            float rxy = (float)Math.Sqrt(n.X * n.X + n.Y * n.Y);
            float sMin = n.Z < 0 ? -1f : -rxy;
            float sMax = n.Z > 0 ? 1f : rxy;
            float a0 = Math.Max(s0, sMin);
            float a1 = Math.Min(s1, sMax);
            if (a1 <= a0 + 1e-4f) return false;

            bool p0 = rxy > 1e-4f && a0 > -rxy + 1e-4f && a0 < rxy - 1e-4f;
            bool p1 = rxy > 1e-4f && a1 > -rxy + 1e-4f && a1 < rxy - 1e-4f;
            float psi = (float)Math.Atan2(n.Y, n.X);

            if (p0 && p1) {
                float t0 = (float)Math.Acos(Clamp(a0 / rxy, -1, 1));
                float t1 = (float)Math.Acos(Clamp(a1 / rxy, -1, 1));
                float s1Start, s1End, s0Start, s0End;
                if (VisibleArc(n, u, v, a1, out s1Start, out s1End) == 0 ||
                    VisibleArc(n, u, v, a0, out s0Start, out s0End) == 0) return false;
                float f1, t1a, fs1, ts1, f0, t0a, fs0, ts0;
                OrientedArcBounds(n, u, v, a1, s1Start, s1End, psi + t1, out f1, out t1a, out fs1, out ts1);
                OrientedArcBounds(n, u, v, a0, s0Start, s0End, psi - t0, out f0, out t0a, out fs0, out ts0);
                path.FillType = SKPathFillType.Winding;
                AppendArc(path, n, u, v, a1, f1, t1a, true);
                AppendSilArc(path, ts1, fs0);
                AppendArc(path, n, u, v, a0, f0, t0a, false);
                AppendSilArc(path, ts0, fs1);
                path.Close();
                return true;
            }
            if (p0) {
                float t0 = (float)Math.Acos(Clamp(a0 / rxy, -1, 1));
                float s0Start, s0End, s1Start, s1End;
                if (VisibleArc(n, u, v, a0, out s0Start, out s0End) == 0) return false;
                float f0, t0a, fs0, ts0;
                OrientedArcBounds(n, u, v, a0, s0Start, s0End, psi - t0, out f0, out t0a, out fs0, out ts0);
                path.FillType = SKPathFillType.EvenOdd;
                AppendArc(path, n, u, v, a0, f0, t0a, true);
                AppendSilArcVia(path, ts0, fs0, psi);
                path.Close();
                if (a1 < 0.999f && VisibleArc(n, u, v, a1, out s1Start, out s1End) == 2)
                    AppendFullEllipse(path, n, u, v, a1);
                return true;
            }
            if (p1) {
                float t1 = (float)Math.Acos(Clamp(a1 / rxy, -1, 1));
                float s1Start, s1End, s0Start, s0End;
                if (VisibleArc(n, u, v, a1, out s1Start, out s1End) == 0) return false;
                float f1, t1a, fs1, ts1;
                OrientedArcBounds(n, u, v, a1, s1Start, s1End, psi + t1, out f1, out t1a, out fs1, out ts1);
                path.FillType = SKPathFillType.EvenOdd;
                AppendArc(path, n, u, v, a1, f1, t1a, true);
                AppendSilArcVia(path, ts1, fs1, psi + (float)Math.PI);
                path.Close();
                if (a0 > -0.999f && VisibleArc(n, u, v, a0, out s0Start, out s0End) == 2)
                    AppendFullEllipse(path, n, u, v, a0);
                return true;
            }
            // Both ends full or covering entire front hemisphere.
            float e0Start, e0End, e1Start, e1End;
            bool f0e = a0 > -0.999f && VisibleArc(n, u, v, a0, out e0Start, out e0End) == 2;
            bool f1e = a1 < 0.999f && VisibleArc(n, u, v, a1, out e1Start, out e1End) == 2;
            path.FillType = SKPathFillType.EvenOdd;
            if (n.Z >= 0) {
                if (a0 <= -rxy + 1e-4f) path.AddCircle(0, 0, BallRadius);
                else if (f0e) AppendFullEllipse(path, n, u, v, a0);
                if (f1e) AppendFullEllipse(path, n, u, v, a1);
            } else {
                if (a1 >= rxy - 1e-4f) path.AddCircle(0, 0, BallRadius);
                else if (f1e) AppendFullEllipse(path, n, u, v, a1);
                if (f0e) AppendFullEllipse(path, n, u, v, a0);
            }
            return !path.IsEmpty;
        }

        static SKPoint ClampTail(float x, float y)
        {
            const float maxR = 15.8f;
            float l = (float)Math.Sqrt(x * x + y * y);
            if (l > maxR) { x *= maxR / l; y *= maxR / l; }
            return new SKPoint(x, y);
        }

        // Compute tail control points anchored to the squashed ball perimeter.
        void BuildTail(ToyState state)
        {
            float a = state.TailAngle;
            float dx = (float)Math.Cos(a), dy = (float)Math.Sin(a);
            float nx = -dy, ny = dx;
            float curl = Clamp(state.TailCurl, 0, 1);
            float wave = (float)Math.Sin(state.TailWave);
            float wave2 = (float)Math.Sin(state.TailWave - 1.25f);

            // Anchor inside the squashed ellipse rim so the strand never detaches.
            float sx = state.SquashX > 0.5f ? state.SquashX : 1;
            float sy = state.SquashY > 0.5f ? state.SquashY : 1;
            float ca = (float)Math.Cos(state.SquashAngle), sa = (float)Math.Sin(state.SquashAngle);
            float lx = dx * ca + dy * sa, ly = -dx * sa + dy * ca;
            float ex = lx * (BallRadius - 1.1f) * sx, ey = ly * (BallRadius - 1.1f) * sy;
            float p0x = ex * ca - ey * sa, p0y = ex * sa + ey * ca;

            float stream = 1 - curl;
            SKPoint p1 = ClampTail(dx * (BallRadius + 1.8f) + nx * (1.7f * curl + wave * 2.1f * stream),
                                   dy * (BallRadius + 1.8f) + ny * (1.7f * curl + wave * 2.1f * stream));
            SKPoint p2 = ClampTail(dx * (BallRadius + 3.7f) + nx * (-2.0f * curl - wave * 2.5f * stream),
                                   dy * (BallRadius + 3.7f) + ny * (-2.0f * curl - wave * 2.5f * stream));
            SKPoint p3 = ClampTail(dx * (BallRadius + 4.3f) + nx * (1.1f * curl + wave2 * 1.8f * stream),
                                   dy * (BallRadius + 4.3f) + ny * (1.1f * curl + wave2 * 1.8f * stream));

            tailPath.Rewind();
            tailPath.MoveTo(p0x, p0y);
            tailPath.CubicTo(p1.X, p1.Y, p2.X, p2.Y, p3.X, p3.Y);
            SKPoint p4 = ClampTail(dx * (BallRadius + 4.3f + 0.1f * stream) + nx * (2.9f * curl + wave2 * 2.0f * stream),
                                   dy * (BallRadius + 4.3f + 0.1f * stream) + ny * (2.9f * curl + wave2 * 2.0f * stream));
            SKPoint p5 = ClampTail(dx * (BallRadius + 2.6f + 0.9f * stream) + nx * (2.8f * curl + wave2 * 1.4f * stream),
                                   dy * (BallRadius + 2.6f + 0.9f * stream) + ny * (2.8f * curl + wave2 * 1.4f * stream));
            float q1x = p3.X + (p4.X - p3.X) * curl, q1y = p3.Y + (p4.Y - p3.Y) * curl;
            float q2x = p3.X + (p5.X - p3.X) * curl, q2y = p3.Y + (p5.Y - p3.Y) * curl;
            tailPath.CubicTo(q1x, q1y, q2x, q2y, q2x, q2y);
        }

        void RenderBall(SKCanvas g, ToyState state, int side)
        {
            if (shadeShader == null) {
                shadeShader = SKShader.CreateRadialGradient(
                    new SKPoint(4.2f, 4.4f), BallRadius * 1.35f,
                    new SKColor[] { new SKColor(28, 16, 4, 42), new SKColor(28, 16, 4, 0) },
                    new float[] { 0, 1 }, SKShaderTileMode.Clamp);
                shadePaint.Shader = shadeShader;
            }
            float sx = state.SquashX > 0.5f ? state.SquashX : 1;
            float sy = state.SquashY > 0.5f ? state.SquashY : 1;
            float deg = state.SquashAngle * (float)(180 / Math.PI);

            g.Clear(SKColors.Transparent);
            g.Save();
            g.Scale(side / 40f);
            g.Translate(20, 20);

            BuildTail(state);
            ballPath.Rewind();
            ballPath.AddCircle(0, 0, BallRadius);

            // 1. Unified white sticker rim behind tail and ball.
            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeCap = SKStrokeCap.Round;
            paint.StrokeJoin = SKStrokeJoin.Round;
            paint.Color = SKColors.White;
            paint.StrokeWidth = 4.2f;
            g.DrawPath(tailPath, paint);
            g.Save();
            g.RotateDegrees(deg);
            g.Scale(sx, sy);
            paint.StrokeWidth = 4.8f;
            g.DrawPath(ballPath, paint);
            g.Restore();

            // 2. Dynamic loose yarn strand behind the sphere.
            paint.Color = palette.Ink;
            paint.StrokeWidth = 2.65f;
            g.DrawPath(tailPath, paint);
            paint.Color = palette.Base;
            paint.StrokeWidth = 1.5f;
            g.DrawPath(tailPath, paint);

            // 3. Squashed/stretched ball clipped with 3D woven yarn bands and fixed lighting.
            g.Save();
            g.RotateDegrees(deg);
            g.Scale(sx, sy);

            paint.Style = SKPaintStyle.Fill;
            paint.Color = palette.Base;
            g.DrawPath(ballPath, paint);

            g.Save();
            g.ClipPath(ballPath, SKClipOperation.Intersect, true);

            for (int b = 0; b < Bands.Length; b++) {
                Band band = Bands[b];
                Vec3 n = Vec3.Transform(state, band.Normal);
                Vec3 u = Vec3.Transform(state, band.U);
                Vec3 v = Vec3.Transform(state, band.V);
                float[] gs = band.Grooves;
                if (BuildBandMask(bandPath, n, u, v, gs[0], gs[gs.Length - 1])) {
                    paint.Style = SKPaintStyle.Fill;
                    paint.Color = b == 0 ? palette.Band0 : b == 1 ? palette.Band1 : palette.Band2;
                    g.DrawPath(bandPath, paint);
                }
                linePath.Rewind();
                for (int i = 0; i < gs.Length; i++) {
                    float a0, a1;
                    int vis = VisibleArc(n, u, v, gs[i], out a0, out a1);
                    if (vis == 0) continue;
                    if (vis == 2) AppendFullEllipse(linePath, n, u, v, gs[i]);
                    else AppendArc(linePath, n, u, v, gs[i], a0, a1, true);
                }
                paint.Style = SKPaintStyle.Stroke;
                paint.StrokeCap = SKStrokeCap.Round;
                paint.StrokeJoin = SKStrokeJoin.Round;
                paint.Color = palette.Ink;
                paint.StrokeWidth = 0.85f;
                g.DrawPath(linePath, paint);
            }

            // Fixed world-space warm shadow (bottom-right) and highlight arc (top-left).
            g.DrawCircle(0, 0, BallRadius, shadePaint);

            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeCap = SKStrokeCap.Round;
            paint.Color = palette.Highlight;
            paint.StrokeWidth = 1.95f;
            float hr = BallRadius - 2.4f;
            linePath.Rewind();
            linePath.AddArc(new SKRect(-hr, -hr, hr, hr), 204, 54);
            g.DrawPath(linePath, paint);

            paint.Style = SKPaintStyle.Fill;
            paint.Color = palette.Specular;
            float sa = (float)(274 * Math.PI / 180);
            g.DrawCircle((float)Math.Cos(sa) * hr, (float)Math.Sin(sa) * hr, 0.88f, paint);

            g.Restore(); // Clip

            // 4. Outer crisp ink border around the ball.
            paint.Style = SKPaintStyle.Stroke;
            paint.Color = palette.Ink;
            paint.StrokeWidth = 1.55f;
            g.DrawPath(ballPath, paint);

            g.Restore();
            g.Restore();
            g.Flush();
        }

        void EnsureSurface(int side)
        {
            if (surfaceSide == side && surface != null && dibBitmap != IntPtr.Zero && maskBitmap != IntPtr.Zero) return;
            ReleaseSurface();
            surfaceSide = side;
            surface = new SKBitmap(side, side, SKColorType.Bgra8888, SKAlphaType.Premul);
            canvas = new SKCanvas(surface);
            BitmapInfo info = new BitmapInfo {
                size = 40,
                width = side,
                height = side, // Positive height = standard bottom-up DIB for CreateIconIndirect.
                planes = 1,
                depth = 32
            };
            dibBitmap = CreateDIBSection(IntPtr.Zero, ref info, 0, out dibPixels, IntPtr.Zero, 0);
            int stride = ((side + 15) / 16) * 2;
            maskBitmap = CreateBitmap(side, side, 1, 1, new byte[stride * side]);
            rowBuffer = new byte[side * 4];
            if (dibBitmap == IntPtr.Zero || dibPixels == IntPtr.Zero || maskBitmap == IntPtr.Zero) {
                ReleaseSurface();
                throw new InvalidOperationException("Could not allocate yarn cursor surface");
            }
        }

        void ReleaseSurface()
        {
            if (canvas != null) { canvas.Dispose(); canvas = null; }
            if (surface != null) { surface.Dispose(); surface = null; }
            if (dibBitmap != IntPtr.Zero) { CatCursor.DeleteObject(dibBitmap); dibBitmap = IntPtr.Zero; dibPixels = IntPtr.Zero; }
            if (maskBitmap != IntPtr.Zero) { CatCursor.DeleteObject(maskBitmap); maskBitmap = IntPtr.Zero; }
            surfaceSide = 0;
        }

        IntPtr BuildCursor(ToyState state, int side)
        {
            EnsureSurface(side);
            RenderBall(canvas, state, side);
            int stride = side * 4;
            IntPtr src = surface.GetPixels();
            for (int y = 0; y < side; y++) {
                IntPtr srcRow = new IntPtr(src.ToInt64() + (long)y * stride);
                IntPtr dstRow = new IntPtr(dibPixels.ToInt64() + (long)(side - 1 - y) * stride);
                Marshal.Copy(srcRow, rowBuffer, 0, stride);
                Marshal.Copy(rowBuffer, 0, dstRow, stride);
            }
            CatCursor.Info info = new CatCursor.Info {
                x = side / 2,
                y = side / 2,
                color = dibBitmap,
                mask = maskBitmap
            };
            return CreateIconIndirect(ref info);
        }

        internal static SKBitmap RenderBitmap(ToyState state, int side)
        {
            return RenderBitmap(state, side, "black");
        }

        internal static SKBitmap RenderBitmap(ToyState state, int side, string coat)
        {
            using (var renderer = new YarnCursor()) {
                renderer.SetCoat(coat);
                var bitmap = new SKBitmap(side, side, SKColorType.Bgra8888, SKAlphaType.Premul);
                using (var g = new SKCanvas(bitmap))
                    renderer.RenderBall(g, state, side);
                return bitmap;
            }
        }

        internal static IntPtr CreateCursor(ToyState state, int side)
        {
            using (var renderer = new YarnCursor())
                return renderer.BuildCursor(state, side);
        }

        public void Set(bool play)
        {
            Set(play, ToyState.Identity());
        }

        public void Set(bool play, ToyState state)
        {
            if (disposed || requested == play) return;
            requested = play;
            if (!play) { Restore(); return; }
            IntPtr ball = IntPtr.Zero;
            try {
                ball = BuildCursor(state, DefaultSide());
                if (ball == IntPtr.Zero) return;
                for (int i = 0; i < saved.Length; i++) {
                    IntPtr source = LoadCursor(IntPtr.Zero, (IntPtr)CatCursor.Theme[i]);
                    if (source == IntPtr.Zero) return;
                    saved[i] = CopyImage(source, ImageCursor, 0, 0, 0);
                    if (saved[i] == IntPtr.Zero) return;
                }
                for (; installed < saved.Length; installed++) {
                    IntPtr copy = CopyImage(ball, ImageCursor, 0, 0, 0);
                    if (copy == IntPtr.Zero) return;
                    if (!replace(copy, CatCursor.Theme[installed])) {
                        Native.DestroyCursor(copy);
                        return;
                    }
                    slotRevision[installed] = state.Revision;
                }
            } catch (ExternalException) {
                // Play can continue with the normal pointer.
            } finally {
                if (ball != IntPtr.Zero) Native.DestroyCursor(ball);
                if (installed != saved.Length) Restore();
            }
        }

        public void Update(ToyState state)
        {
            if (disposed || !requested || installed != saved.Length) return;
            uint id = currentSlot();
            int index = -1;
            for (int i = 0; i < CatCursor.Theme.Length; i++)
                if (CatCursor.Theme[i] == id) { index = i; break; }
            if (index < 0 || slotRevision[index] == state.Revision) return;
            IntPtr handle = IntPtr.Zero;
            try {
                handle = BuildCursor(state, DefaultSide());
                if (handle == IntPtr.Zero) return;
                if (replace(handle, id)) {
                    slotRevision[index] = state.Revision;
                    handle = IntPtr.Zero; // Ownership transferred to the OS.
                }
            } catch (ExternalException) {
                // Leave the previously displayed frame intact.
            } finally {
                if (handle != IntPtr.Zero) Native.DestroyCursor(handle);
            }
        }

        void Restore()
        {
            bool failed = false;
            for (int i = 0; i < saved.Length; i++) {
                IntPtr copy = saved[i];
                saved[i] = IntPtr.Zero;
                slotRevision[i] = 0;
                if (copy == IntPtr.Zero) continue;
                if (i < installed) {
                    if (replace(copy, CatCursor.Theme[i])) continue;
                    failed = true;
                }
                Native.DestroyCursor(copy);
            }
            installed = 0;
            if (!failed) return;
            // Fall back to the saved Windows scheme if a slot was invalidated.
            if (CursorHider.IsHidden) {
                if (CursorHider.Show()) CursorHider.UseCatTheme();
            } else Native.SystemParametersInfo(Native.SPI_SETCURSORS, 0, IntPtr.Zero, Native.SPIF_SENDCHANGE);
        }

        // Restore system cursors and release GDI staging buffers during session lock
        // without permanently disposing reusable Skia paints and paths.
        public void Suspend()
        {
            if (disposed) return;
            requested = false;
            Restore();
            ReleaseSurface();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            requested = false;
            Restore();
            ReleaseSurface();
            if (shadeShader != null) { shadeShader.Dispose(); shadeShader = null; }
            shadePaint.Dispose();
            paint.Dispose();
            ballPath.Dispose();
            tailPath.Dispose();
            bandPath.Dispose();
            linePath.Dispose();
        }
    }
}
