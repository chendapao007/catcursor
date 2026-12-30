// Pointer artwork uses a 40-unit square. Resize chevrons rotate around the
// cat's face, while the arrow, fingertip and text beam have distinct hotspots.
// Supports all 8 cat breeds with bespoke coat markings, paw accents, and resize heads.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace CatCursorLite
{
    static class CatCursor
    {
        public const uint Arrow = 32512, Text = 32513, Link = 32649;
        public const uint Yarn = 0; // Artwork only, never a Windows cursor slot.
        public const uint NWSE = 32642, NESW = 32643, WE = 32644, NS = 32645, Move = 32646;
        public static readonly uint[] Ids = { WE, NS, NWSE, NESW, Move };
        public static readonly uint[] Theme = { Arrow, Link, Text, WE, NS, NWSE, NESW, Move };
        public static readonly string[] Breeds = { "black", "orange", "british", "siamese", "ragdoll", "silver", "calico", "tuxedo" };

        static readonly Color Ink = Color.FromArgb(16, 15, 18);
        static readonly Color Gold = Color.FromArgb(255, 189, 57);

        sealed class CoatTheme
        {
            public readonly string Key;
            public readonly bool ClassicBlack;
            public readonly Color Body, Outline, Stripe, Accent, Paw, PawRim;
            public readonly Color ChevronBorder, ChevronFill;
            public readonly Color HeadFill, Eye, Lid, Pupil;
            public readonly bool HasPupil;

            public CoatTheme(string key, bool classicBlack,
                Color body, Color outline, Color stripe, Color accent, Color paw, Color pawRim,
                Color chevronBorder, Color chevronFill,
                Color headFill, Color eye, Color lid, bool hasPupil, Color pupil)
            {
                Key = key;
                ClassicBlack = classicBlack;
                Body = body;
                Outline = outline;
                Stripe = stripe;
                Accent = accent;
                Paw = paw;
                PawRim = pawRim;
                ChevronBorder = chevronBorder;
                ChevronFill = chevronFill;
                HeadFill = headFill;
                Eye = eye;
                Lid = lid;
                HasPupil = hasPupil;
                Pupil = pupil;
            }
        }

        static Color Hex(int r, int g, int b) { return Color.FromArgb(255, r, g, b); }

        static readonly CoatTheme[] Themes = {
            new CoatTheme("black", true,
                body: Ink, outline: Ink, stripe: Ink, accent: Gold, paw: Gold, pawRim: Color.Transparent,
                chevronBorder: Ink, chevronFill: Gold,
                headFill: Ink, eye: Gold, lid: Gold, hasPupil: false, pupil: Ink),

            new CoatTheme("orange", false,
                body: Hex(0xEE, 0x8E, 0x35), outline: Hex(0x8C, 0x3E, 0x0B), stripe: Hex(0xC5, 0x5F, 0x14),
                accent: Hex(0xFF, 0xF3, 0xD6), paw: Hex(0xFF, 0xF3, 0xD6), pawRim: Hex(0x9C, 0x45, 0x0C),
                chevronBorder: Hex(0x9C, 0x45, 0x0C), chevronFill: Hex(0xFF, 0xE6, 0xA8),
                headFill: Hex(0xEE, 0x8E, 0x35), eye: Hex(0xFF, 0xF3, 0xD6), lid: Hex(0x4A, 0x1F, 0x06),
                hasPupil: true, pupil: Hex(0x1D, 0x0D, 0x04)),

            new CoatTheme("british", false,
                body: Hex(0x78, 0x89, 0x9F), outline: Hex(0x36, 0x42, 0x58), stripe: Hex(0x96, 0xA8, 0xBE),
                accent: Hex(0xFF, 0xC2, 0x51), paw: Hex(0xFF, 0xC2, 0x51), pawRim: Hex(0x3B, 0x47, 0x5E),
                chevronBorder: Hex(0x36, 0x42, 0x58), chevronFill: Hex(0xFF, 0xC2, 0x51),
                headFill: Hex(0x78, 0x89, 0x9F), eye: Hex(0xFF, 0xC2, 0x51), lid: Hex(0x29, 0x36, 0x4E),
                hasPupil: true, pupil: Hex(0x18, 0x15, 0x21)),

            new CoatTheme("siamese", false,
                body: Hex(0xEF, 0xD5, 0xB0), outline: Hex(0x53, 0x3B, 0x39), stripe: Hex(0x53, 0x3B, 0x39),
                accent: Hex(0x55, 0xCC, 0xF6), paw: Hex(0x63, 0xD5, 0xFF), pawRim: Hex(0x53, 0x3B, 0x39),
                chevronBorder: Hex(0x53, 0x3B, 0x39), chevronFill: Hex(0x79, 0xDE, 0xFF),
                headFill: Hex(0xEF, 0xD5, 0xB0), eye: Hex(0x79, 0xDE, 0xFF), lid: Hex(0xFF, 0xDD, 0xAD),
                hasPupil: true, pupil: Hex(0x18, 0x15, 0x21)),

            new CoatTheme("ragdoll", false,
                body: Hex(0xF7, 0xEF, 0xE5), outline: Hex(0x6E, 0x61, 0x5C), stripe: Hex(0x84, 0x77, 0x72),
                accent: Hex(0x62, 0xCA, 0xF7), paw: Hex(0x72, 0xD4, 0xFF), pawRim: Hex(0x6E, 0x61, 0x5C),
                chevronBorder: Hex(0x6E, 0x61, 0x5C), chevronFill: Hex(0x93, 0xE7, 0xFF),
                headFill: Hex(0xF7, 0xEF, 0xE5), eye: Hex(0x79, 0xDB, 0xFF), lid: Hex(0x38, 0x2F, 0x32),
                hasPupil: true, pupil: Hex(0x18, 0x15, 0x21)),

            new CoatTheme("silver", false,
                body: Hex(0xC6, 0xCD, 0xD3), outline: Hex(0x3E, 0x45, 0x52), stripe: Hex(0x51, 0x58, 0x65),
                accent: Hex(0x88, 0xC4, 0x56), paw: Hex(0x91, 0xCB, 0x5E), pawRim: Hex(0x3A, 0x48, 0x3F),
                chevronBorder: Hex(0x3E, 0x45, 0x52), chevronFill: Hex(0x99, 0xCC, 0x66),
                headFill: Hex(0xC6, 0xCD, 0xD3), eye: Hex(0x99, 0xCC, 0x66), lid: Hex(0x2C, 0x3A, 0x35),
                hasPupil: true, pupil: Hex(0x18, 0x15, 0x21)),

            new CoatTheme("calico", false,
                body: Hex(0xFF, 0xF7, 0xE9), outline: Hex(0x5E, 0x46, 0x3B), stripe: Hex(0xE9, 0x8A, 0x38),
                accent: Hex(0x84, 0xC2, 0x63), paw: Hex(0x8B, 0xC6, 0x6A), pawRim: Hex(0x4E, 0x40, 0x35),
                chevronBorder: Hex(0x5E, 0x46, 0x3B), chevronFill: Hex(0x93, 0xC9, 0x74),
                headFill: Hex(0xFF, 0xF7, 0xE9), eye: Hex(0x8E, 0xC6, 0x6E), lid: Hex(0x66, 0x3D, 0x2C),
                hasPupil: true, pupil: Hex(0x18, 0x15, 0x21)),

            new CoatTheme("tuxedo", false,
                body: Hex(0x24, 0x22, 0x31), outline: Hex(0x12, 0x10, 0x1A), stripe: Hex(0xFF, 0xF7, 0xE9),
                accent: Hex(0xFF, 0xD6, 0x67), paw: Hex(0xFF, 0xD6, 0x67), pawRim: Hex(0x16, 0x14, 0x20),
                chevronBorder: Hex(0x24, 0x22, 0x31), chevronFill: Hex(0xFF, 0xD6, 0x67),
                headFill: Hex(0x24, 0x22, 0x31), eye: Hex(0xFF, 0xD6, 0x67), lid: Hex(0xFF, 0xDC, 0x86),
                hasPupil: true, pupil: Hex(0x18, 0x15, 0x21))
        };

        static CoatTheme Resolve(string coat)
        {
            if (!string.IsNullOrEmpty(coat))
            {
                for (int i = 0; i < Themes.Length; i++)
                    if (Themes[i].Key == coat) return Themes[i];
            }
            return Themes[0];
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct Info
        {
            public int isIcon, x, y;
            public IntPtr mask, color;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct CursorState
        {
            public int size, flags;
            public IntPtr cursor;
            public Native.POINT position;
        }

        [DllImport("user32.dll")] static extern IntPtr CreateIconIndirect(ref Info info);
        [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CursorState state);
        [DllImport("user32.dll")] static extern IntPtr LoadCursor(IntPtr module, IntPtr resource);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
        [DllImport("gdi32.dll")] static extern IntPtr CreateBitmap(int w, int h, uint planes, uint depth, byte[] bits);
        [DllImport("gdi32.dll")] internal static extern bool DeleteObject(IntPtr obj);

        public static uint Current()
        {
            CursorState state = new CursorState { size = Marshal.SizeOf(typeof(CursorState)) };
            if (!GetCursorInfo(ref state) || state.cursor == IntPtr.Zero || state.flags != 1) return 0;
            foreach (uint id in Ids)
                if (state.cursor == LoadCursor(IntPtr.Zero, (IntPtr)id)) return id;
            return 0;
        }

        public static uint CurrentRole()
        {
            CursorState state = new CursorState { size = Marshal.SizeOf(typeof(CursorState)) };
            if (!GetCursorInfo(ref state) || state.cursor == IntPtr.Zero || state.flags != 1) return 0;
            foreach (uint id in Theme)
                if (state.cursor == LoadCursor(IntPtr.Zero, (IntPtr)id)) return id;
            return 0;
        }

        static Pen Stroke(Color color, float width)
        {
            return new Pen(color, width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        }

        static void Arrows(Graphics g, float angle, bool pressed, CoatTheme t)
        {
            GraphicsState state = g.Save();
            g.RotateTransform(angle);
            float gap = (Math.Abs(angle) == 45 ? 1.5f : 0) + (pressed ? 0.9f : 0);
            using (Pen rim = Stroke(Color.White, 7.6f))
            using (Pen border = Stroke(t.ChevronBorder, 4.7f))
            using (Pen fill = Stroke(t.ChevronFill, 1.95f))
            {
                for (int d = -1; d <= 1; d += 2)
                {
                    PointF[] points = { new PointF(d * (10.7f + gap), -4.2f),
                        new PointF(d * (14.7f + gap), 0), new PointF(d * (10.7f + gap), 4.2f) };
                    g.DrawLines(rim, points);
                    g.DrawLines(border, points);
                    g.DrawLines(fill, points);
                }
            }
            g.Restore(state);
        }

        static void PaintHeadMarkings(Graphics g, CoatTheme t)
        {
            if (t.Key == "orange" || t.Key == "silver")
            {
                using (Pen stripe = Stroke(t.Stripe, 0.92f))
                {
                    g.DrawLine(stripe, 0f, -4.6f, 0f, -2.0f);
                    g.DrawLine(stripe, -2.05f, -4.4f, -1.65f, -2.2f);
                    g.DrawLine(stripe, 2.05f, -4.4f, 1.65f, -2.2f);
                }
            }
            else if (t.Key == "siamese")
            {
                using (SolidBrush seal = new SolidBrush(t.Stripe))
                {
                    // Seal-brown pointed ears and signature oval mask.
                    g.FillRectangle(seal, -7f, -8f, 5.2f, 4.4f);
                    g.FillRectangle(seal, 1.8f, -8f, 5.2f, 4.4f);
                    g.FillEllipse(seal, -4.9f, -3.0f, 9.8f, 7.6f);
                }
            }
            else if (t.Key == "ragdoll")
            {
                using (SolidBrush hood = new SolidBrush(t.Stripe))
                using (SolidBrush blaze = new SolidBrush(t.HeadFill))
                {
                    g.FillRectangle(hood, -7.5f, -8f, 15f, 8.2f);
                    g.FillPolygon(blaze, new PointF[] {
                        new PointF(0f, -2.4f), new PointF(-5.5f, 5.8f), new PointF(5.5f, 5.8f)
                    });
                }
            }
            else if (t.Key == "calico")
            {
                using (SolidBrush dark = new SolidBrush(Hex(0x24, 0x22, 0x31)))
                using (SolidBrush orange = new SolidBrush(t.Stripe))
                {
                    // Viewer-left ear dark ink, viewer-right ear warm orange (matches 3D Calico).
                    g.FillPolygon(dark, new PointF[] {
                        new PointF(-7.5f, -8f), new PointF(0.2f, -8f),
                        new PointF(-0.4f, -1.4f), new PointF(-7.5f, 0.6f)
                    });
                    g.FillPolygon(orange, new PointF[] {
                        new PointF(0.2f, -8f), new PointF(7.5f, -8f),
                        new PointF(7.5f, 1.1f), new PointF(0.4f, -1.5f)
                    });
                }
            }
            else if (t.Key == "tuxedo")
            {
                using (SolidBrush white = new SolidBrush(t.Stripe))
                {
                    // Crisp white tuxedo muzzle blaze and lower chin bib, leaving dark brow room for eyes.
                    g.FillPolygon(white, new PointF[] {
                        new PointF(0f, -0.2f), new PointF(-3.7f, 5.8f), new PointF(3.7f, 5.8f)
                    });
                }
            }
        }

        static void Head(Graphics g, bool pressed, CoatTheme t)
        {
            using (GraphicsPath path = new GraphicsPath())
            using (Pen outline = Stroke(Color.White, t.ClassicBlack ? 3.6f : 4.1f))
            using (SolidBrush fill = new SolidBrush(t.HeadFill))
            using (SolidBrush eyes = new SolidBrush(t.Eye))
            using (SolidBrush pupil = new SolidBrush(t.Pupil))
            using (Pen lids = Stroke(t.Lid, 1.45f))
            {
                float cheek = t.Key == "british" ? 7.35f : 7f;
                path.AddBezier(-6, -1, -6, -3, -6, -7, -5, -7);
                path.AddBezier(-5, -7, -4, -7, -2, -5, -1.5f, -4.5f);
                path.AddLine(-1.5f, -4.5f, 1.5f, -4.5f);
                path.AddBezier(1.5f, -4.5f, 2, -5, 4, -7, 5, -7);
                path.AddBezier(5, -7, 6, -7, 6, -3, 6, -1);
                path.AddBezier(6, -1, cheek, 3, 4, 5.5f, 0, 5.5f);
                path.AddBezier(0, 5.5f, -4, 5.5f, -cheek, 3, -6, -1);
                path.CloseFigure();

                g.DrawPath(outline, path);
                g.FillPath(fill, path);

                if (!t.ClassicBlack)
                {
                    GraphicsState clip = g.Save();
                    g.SetClip(path, CombineMode.Intersect);
                    PaintHeadMarkings(g, t);
                    g.Restore(clip);

                    using (Pen edge = Stroke(t.Outline, 1.2f))
                        g.DrawPath(edge, path);
                }

                for (int d = -1; d <= 1; d += 2)
                {
                    float x = 2.4f * d;
                    if (pressed)
                    {
                        g.DrawLine(lids, x - d * 1.1f, 0.45f, x + d * 1.1f, -0.4f);
                    }
                    else if (!t.HasPupil)
                    {
                        g.FillEllipse(eyes, x - 1.06f, -1.52f, 2.12f, 3.04f);
                    }
                    else
                    {
                        g.FillEllipse(eyes, x - 1.38f, -1.78f, 2.76f, 3.56f);
                        g.FillEllipse(pupil, x - 0.80f, -1.14f, 1.60f, 2.28f);
                    }
                }
            }
        }

        static void Paw(Graphics g, float x, float y, float scale, float angle, CoatTheme t)
        {
            var saved = g.Save();
            g.TranslateTransform(x, y);
            g.RotateTransform(angle);
            g.ScaleTransform(scale, scale);
            using (var pad = new GraphicsPath())
            using (var brush = new SolidBrush(t.Paw))
            {
                pad.AddBezier(-3.8f, 2.4f, -3.8f, 1.2f, -1.6f, -1.2f, 0, -1.2f);
                pad.AddBezier(0, -1.2f, 1.6f, -1.2f, 3.8f, 1.2f, 3.8f, 2.4f);
                pad.AddBezier(3.8f, 2.4f, 3.8f, 5, 1.3f, 3.6f, 0, 3.6f);
                pad.AddBezier(0, 3.6f, -1.3f, 3.6f, -3.8f, 5, -3.8f, 2.4f);
                if (t.PawRim.A > 0)
                {
                    using (var rim = Stroke(t.PawRim, 1.05f))
                    {
                        g.DrawPath(rim, pad);
                        g.DrawEllipse(rim, -1.4f, -5.5f, 2.8f, 3.1f);
                        for (int d = -1; d <= 1; d += 2)
                            g.DrawEllipse(rim, d * 3.65f - 1.35f, -3.7f, 2.7f, 3.1f);
                    }
                }
                g.FillPath(brush, pad);
                g.FillEllipse(brush, -1.4f, -5.5f, 2.8f, 3.1f);
                for (int d = -1; d <= 1; d += 2)
                    g.FillEllipse(brush, d * 3.65f - 1.35f, -3.7f, 2.7f, 3.1f);
            }
            g.Restore(saved);
        }

        static void PaintPointerMarkings(Graphics g, uint id, CoatTheme t)
        {
            if (t.Key == "orange" || t.Key == "silver")
            {
                using (var stripe = Stroke(t.Stripe, 2.0f))
                {
                    if (id == Arrow)
                    {
                        g.DrawLine(stripe, 4f, 4.5f, 15.5f, 9.2f);
                        g.DrawLine(stripe, 4.2f, 9.4f, 20.5f, 15.6f);
                        g.DrawLine(stripe, 13.5f, 24.5f, 20.5f, 27.6f);
                    }
                    else if (id == Link)
                    {
                        g.DrawLine(stripe, 9.5f, 7.2f, 17.5f, 8.8f);
                        g.DrawLine(stripe, 10.0f, 12.2f, 17.5f, 13.4f);
                        g.DrawLine(stripe, 26f, 18.2f, 35.5f, 20.5f);
                    }
                    else
                    {
                        g.DrawLine(stripe, 13.5f, 6.2f, 16.8f, 8.5f);
                        g.DrawLine(stripe, 26.5f, 6.2f, 23.2f, 8.5f);
                    }
                }
            }
            else if (t.Key == "british")
            {
                using (var sheen = Stroke(t.Stripe, 1.8f))
                {
                    if (id == Arrow) g.DrawLine(sheen, 3.5f, 4.2f, 22f, 18.5f);
                    else if (id == Link) g.DrawLine(sheen, 11.5f, 4.5f, 11.5f, 19f);
                    else g.DrawLine(sheen, 15f, 9.5f, 25f, 9.5f);
                }
            }
            else if (t.Key == "siamese")
            {
                using (var seal = new SolidBrush(t.Stripe))
                {
                    if (id == Arrow)
                    {
                        // Seal-brown dipped tip and tail heel.
                        g.FillPolygon(seal, new PointF[] {
                            new PointF(0f, 0f), new PointF(16f, 0f),
                            new PointF(11.2f, 11.5f), new PointF(0f, 11.5f)
                        });
                        g.FillEllipse(seal, 13.5f, 26.5f, 10f, 11f);
                    }
                    else if (id == Link)
                    {
                        g.FillRectangle(seal, 9f, 0f, 9f, 9.5f);
                        g.FillRectangle(seal, 17.5f, 10f, 18.5f, 8.5f);
                    }
                    else
                    {
                        g.FillRectangle(seal, 11f, 3f, 18f, 8.4f);
                        g.FillRectangle(seal, 12f, 29.5f, 16f, 5f);
                    }
                }
            }
            else if (t.Key == "ragdoll")
            {
                using (var taupe = new SolidBrush(t.Stripe))
                {
                    if (id == Arrow)
                    {
                        g.FillPolygon(taupe, new PointF[] {
                            new PointF(0f, 0f), new PointF(21f, 0f),
                            new PointF(15.5f, 13.5f), new PointF(0f, 10.5f)
                        });
                    }
                    else if (id == Link)
                    {
                        g.FillRectangle(taupe, 9f, 0f, 9f, 9.2f);
                        g.FillRectangle(taupe, 17.5f, 10f, 18.5f, 7.2f);
                    }
                    else
                    {
                        g.FillRectangle(taupe, 11f, 3f, 18f, 8.2f);
                    }
                }
            }
            else if (t.Key == "calico")
            {
                using (var orange = new SolidBrush(t.Stripe))
                using (var dark = new SolidBrush(Hex(0x24, 0x22, 0x31)))
                {
                    if (id == Arrow)
                    {
                        g.FillEllipse(orange, 9.5f, 5.5f, 18f, 16.5f);
                        g.FillEllipse(dark, 12f, 24.5f, 12.5f, 13f);
                    }
                    else if (id == Link)
                    {
                        g.FillEllipse(orange, -1.5f, 12.5f, 15.5f, 17f);
                        g.FillEllipse(dark, 23f, 10.5f, 16f, 15f);
                    }
                    else
                    {
                        g.FillRectangle(dark, 11f, 3f, 9f, 8.8f);
                        g.FillRectangle(orange, 20f, 3f, 9f, 8.8f);
                    }
                }
            }
            else if (t.Key == "tuxedo")
            {
                using (var white = new SolidBrush(t.Stripe))
                {
                    if (id == Arrow)
                    {
                        g.FillPolygon(white, new PointF[] {
                            new PointF(1.5f, 1.5f), new PointF(12.2f, 8.2f),
                            new PointF(6.5f, 11.2f), new PointF(1.5f, 8.5f)
                        });
                        g.FillEllipse(white, 13.6f, 26.8f, 9.5f, 10.2f);
                    }
                    else if (id == Link)
                    {
                        g.FillEllipse(white, 9.6f, 0.4f, 7.8f, 8.6f);
                        g.FillRectangle(white, 11f, 31.6f, 20f, 5.5f);
                    }
                    else
                    {
                        g.FillRectangle(white, 14.5f, 8.8f, 11f, 2.5f);
                    }
                }
            }
        }

        static void Pointer(Graphics g, uint id, CoatTheme t)
        {
            using (var path = new GraphicsPath())
            using (var rim = Stroke(Color.White, t.ClassicBlack ? 3.4f : 3.9f))
            using (var fill = new SolidBrush(t.Body))
            {
                if (id == Arrow)
                {
                    path.AddLine(2, 2, 25, 19);
                    path.AddBezier(25, 19, 26, 20, 25, 21, 24, 21);
                    path.AddLine(24, 21, 17, 21.5f);
                    path.AddLine(17, 21.5f, 21, 30);
                    path.AddBezier(21, 30, 22.5f, 33.8f, 17, 36, 15.4f, 32.5f);
                    path.AddLine(15.4f, 32.5f, 11.2f, 23.8f);
                    path.AddLine(11.2f, 23.8f, 5.6f, 29);
                    path.AddBezier(5.6f, 29, 4.6f, 30, 3.7f, 29.2f, 3.6f, 28);
                    path.CloseFigure();
                }
                else if (id == Link)
                {
                    path.AddLine(10, 20, 10, 6);
                    path.AddBezier(10, 6, 10, 1, 17, 1, 17, 6);
                    path.AddLine(17, 6, 17, 13.5f);
                    path.AddBezier(17, 13.5f, 18, 10, 23, 10.6f, 23, 15);
                    path.AddBezier(23, 15, 24, 11.8f, 29, 12, 29, 17);
                    path.AddBezier(29, 17, 30, 14.2f, 35, 15, 35, 20);
                    path.AddBezier(35, 20, 35, 31, 31, 36, 22, 36);
                    path.AddBezier(22, 36, 15, 36, 12, 34, 8, 29);
                    path.AddLine(8, 29, 3, 22);
                    path.AddBezier(3, 22, 0, 17, 5, 14, 10, 20);
                }
                else
                {
                    // Leave the editable line clear between the ears and feet.
                    path.AddPolygon(new PointF[] {new PointF(13,5), new PointF(17,8),
                        new PointF(23,8), new PointF(27,5), new PointF(26,11),
                        new PointF(21.25f,11), new PointF(21.25f,30), new PointF(26,30),
                        new PointF(26,33), new PointF(14,33), new PointF(14,30),
                        new PointF(18.75f,30), new PointF(18.75f,11), new PointF(14,11)});
                }
                path.CloseFigure();
                g.DrawPath(rim, path);
                g.FillPath(fill, path);

                if (!t.ClassicBlack)
                {
                    GraphicsState clip = g.Save();
                    g.SetClip(path, CombineMode.Intersect);
                    PaintPointerMarkings(g, id, t);
                    g.Restore(clip);

                    using (var edge = Stroke(t.Outline, 1.35f))
                        g.DrawPath(edge, path);
                }

                if (id == Arrow) Paw(g, 10.8f, 16.6f, 1, -27, t);
                else if (id == Link) Paw(g, 21.5f, 25.5f, 1.43f, -6, t);
                else
                {
                    if (t.PawRim.A > 0)
                        using (var back = Stroke(t.PawRim, 2.5f)) g.DrawLine(back, 17.8f, 31.5f, 22.2f, 31.5f);
                    using (var accent = Stroke(t.Accent, 1.5f))
                        g.DrawLine(accent, 18, 31.5f, 22, 31.5f);
                }
            }
        }

        static void YarnBall(Graphics g)
        {
            // The paw hits the centre of the ball. Keep the trailing strand
            // inside the same cursor square, away from the contact point.
            using (var rim = Stroke(Color.White, 5.8f))
            using (var edge = Stroke(Ink, 3.6f))
            using (var thread = Stroke(Ink, 1.65f))
            using (var gold = Stroke(Gold, 1.6f))
            using (var fill = new SolidBrush(Gold))
            using (var shine = Stroke(Color.FromArgb(255, 237, 164), 2.2f))
            using (var strand = new GraphicsPath())
            {
                strand.AddBezier(25, 29, 28, 35, 32, 30, 35, 34);
                strand.AddBezier(35, 34, 36, 36, 33, 37, 30, 36);
                g.DrawEllipse(rim, 7, 7, 26, 26);
                g.DrawPath(rim, strand);
                g.DrawPath(edge, strand);
                g.DrawPath(gold, strand);
                g.FillEllipse(fill, 7, 7, 26, 26);
                g.DrawArc(shine, 10, 10, 20, 20, 202, 68);
                g.DrawBezier(thread, 8, 23, 11, 15, 20, 10, 27, 9);
                g.DrawBezier(thread, 11, 28, 14, 20, 22, 15, 31, 14);
                g.DrawBezier(thread, 14, 31, 18, 23, 25, 20, 33, 19);
                g.DrawBezier(thread, 12, 10, 15, 11, 16, 12, 17, 13);
                g.DrawBezier(thread, 8, 15, 10, 15, 11, 16, 12, 16);
                g.DrawBezier(thread, 20, 25, 24, 26, 26, 28, 27, 31);
                g.DrawBezier(thread, 25, 22, 28, 23, 30, 24, 31, 26);
                g.DrawEllipse(thread, 7, 7, 26, 26);
            }
        }

        internal static Bitmap Draw(uint id, bool pressed, int side)
        {
            return Draw(id, pressed, side, "black");
        }

        internal static Bitmap Draw(uint id, bool pressed, int side, string coat)
        {
            CoatTheme theme = Resolve(coat);
            using (Bitmap large = new Bitmap(side * 4, side * 4, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(large))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.ScaleTransform(side / 10f, side / 10f);
                    if (id == Yarn) YarnBall(g);
                    else if (id == Arrow || id == Link || id == Text) Pointer(g, id, theme);
                    else
                    {
                        g.TranslateTransform(20, 20);
                        if (id == WE || id == Move) Arrows(g, 0, pressed, theme);
                        if (id == NS || id == Move) Arrows(g, 90, pressed, theme);
                        if (id == NWSE || id == NESW) Arrows(g, id == NWSE ? 45 : -45, pressed, theme);
                        Head(g, pressed, theme);
                    }
                }
                Bitmap result = new Bitmap(side, side, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(result))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(large, new Rectangle(0, 0, side, side), 0, 0, large.Width, large.Height, GraphicsUnit.Pixel);
                }
                return result;
            }
        }

        public static IntPtr Create(uint id, bool pressed)
        {
            return Create(id, pressed, "black");
        }

        public static IntPtr Create(uint id, bool pressed, string coat)
        {
            int metric = GetSystemMetrics(13); // SM_CXCURSOR
            int side = id == Arrow || id == Link || id == Text || id == Yarn
                ? Math.Max(32, Math.Min(128, metric))
                : Math.Max(40, Math.Min(160, (metric * 5 / 8) * 2));
            return Create(id, pressed, side, coat);
        }

        internal static IntPtr Create(uint id, bool pressed, int side)
        {
            return Create(id, pressed, side, "black");
        }

        internal static IntPtr Create(uint id, bool pressed, int side, string coat)
        {
            Info info = new Info { x = side / 2, y = side / 2 };
            if (id == Arrow || id == Link)
            {
                info.x = (int)Math.Round((id == Arrow ? 2 : 13.5) * side / 40);
                info.y = (int)Math.Round(2.0 * side / 40);
            }
            try
            {
                using (Bitmap image = Draw(id, pressed, side, coat))
                    info.color = image.GetHbitmap(Color.FromArgb(0));
                info.mask = CreateBitmap(side, side, 1, 1, new byte[((side + 15) / 16) * 2 * side]);
                if (info.mask == IntPtr.Zero || info.color == IntPtr.Zero) return IntPtr.Zero;
                return CreateIconIndirect(ref info);
            }
            finally
            {
                if (info.mask != IntPtr.Zero) DeleteObject(info.mask);
                if (info.color != IntPtr.Zero) DeleteObject(info.color);
            }
        }
    }
}
