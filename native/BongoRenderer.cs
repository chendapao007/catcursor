using System;
using System.Globalization;
using SkiaSharp;

namespace CatCursorLite
{
    // Pure desk, peripherals, counter pill & VFX compositor for BongoCat Mver mode.
    // The pet itself is rendered by the EXISTING 3D procedural skeleton & Renderer
    // (Renderer.DrawBongoBack behind the desk + Renderer.DrawBongoFrontArms over the mouse/keyboard).
    sealed class BongoRenderer : IDisposable
    {
        static readonly SKColor InkColor = new SKColor(0x2B, 0x25, 0x28);
        static readonly SKColor StickerColor = new SKColor(0xF6, 0xF6, 0xF3);
        static readonly SKColor PinkBean = new SKColor(0xF3, 0xA8, 0xB6);
        static readonly SKColor LmbColor = new SKColor(0x79, 0xD2, 0xFF);
        static readonly SKColor RmbColor = new SKColor(0xFF, 0x9B, 0xB3);
        static readonly SKColor WheelLit = new SKColor(0xFF, 0xD1, 0x66);
        static readonly SKColor WheelIdle = new SKColor(0x64, 0x74, 0x8B);
        static readonly SKColor PadFill = new SKColor(0xDF, 0xE4, 0xEE);
        static readonly SKColor KbCase = new SKColor(0x30, 0x35, 0x42);
        static readonly SKColor KbLip = new SKColor(0x1E, 0x22, 0x2B);
        static readonly SKColor KeySkirt = new SKColor(0xB8, 0xBF, 0xCE);
        static readonly SKColor KeyTop = new SKColor(0xF5, 0xF7, 0xFB);
        static readonly SKColor MouseBody = new SKColor(0xF8, 0xFA, 0xFC);

        readonly SKPaint fill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        readonly SKPaint stroke = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
        readonly SKPaint dashStroke = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.8f, Color = new SKColor(0x2B, 0x25, 0x28, 72) };
        readonly SKPaint textPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        readonly SKPaint textHalo = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.4f, StrokeJoin = SKStrokeJoin.Round, Color = SKColors.White };
        readonly SKPathEffect stitchDash = SKPathEffect.CreateDash(new float[] { 1.8f, 1.4f }, 0f);
        readonly SKPath workPath = new SKPath();
        readonly SKPath deskBackClip = new SKPath();
        readonly SKPath armBorderClip = new SKPath();
        readonly SKTypeface monoType;
        readonly SKTypeface uiType;
        readonly SKFont counterFont;
        readonly SKFont chipFont;
        readonly SKFont zFontSmall, zFontBig;
        readonly SKShader deskShader;

        public BongoRenderer()
        {
            dashStroke.PathEffect = stitchDash;
            monoType = SKTypeface.FromFamilyName("Consolas", SKFontStyle.Bold) ?? SKTypeface.Default;
            uiType = SKTypeface.FromFamilyName("Microsoft YaHei UI", SKFontStyle.Bold) ?? SKTypeface.Default;
            counterFont = new SKFont(monoType, 6.2f);
            chipFont = new SKFont(uiType, 5.4f);
            zFontSmall = new SKFont(uiType, 6.8f);
            zFontBig = new SKFont(uiType, 8.6f);
            deskShader = SKShader.CreateLinearGradient(
                new SKPoint(0f, BongoState.DeskY0),
                new SKPoint(0f, BongoState.LogicalH - BongoState.OriginY),
                new SKColor[] { new SKColor(0xFF, 0xFF, 0xFF), new SKColor(0xFA, 0xF7, 0xF2), new SKColor(0xEF, 0xEA, 0xE2) },
                new float[] { 0f, 0.65f, 1f },
                SKShaderTileMode.Clamp);
        }

        public void Draw(SKCanvas c, Renderer petRenderer, Motion bongoPose, BongoState s,
            int targetW, int targetH, bool showCounter, bool mirrored, bool dragUnlocked)
        {
            float sx = targetW / BongoState.LogicalW;
            float sy = targetH / BongoState.LogicalH;
            float scale = Math.Min(sx, sy);
            float offX = (targetW - BongoState.LogicalW * scale) * 0.5f;
            float offY = targetH - BongoState.LogicalH * scale; // Flush at bottom edge.

            float minX = -BongoState.OriginX;
            float maxX = BongoState.LogicalW - BongoState.OriginX;
            float maxY = BongoState.LogicalH - BongoState.OriginY;
            float yOff = s.DeskDip;

            c.Save();
            c.Translate(offX + BongoState.OriginX * scale, offY + BongoState.OriginY * scale);
            c.Scale(scale, scale);

            // 1. Warm music stage halo behind the real 3D pet.
            if (s.MusicActive || s.MusicBeatPulse > 0.03f)
            {
                float r = 68f + s.MusicBeatPulse * 12f;
                byte a0 = (byte)Math.Min(165, (int)((0.26f + s.MusicBeatPulse * 0.24f) * 255f));
                byte a1 = (byte)Math.Min(120, (int)((0.12f + s.MusicBeatPulse * 0.14f) * 255f));
                using (var halo = SKShader.CreateRadialGradient(
                    new SKPoint(0f, -34f), r,
                    new SKColor[] { new SKColor(0xFF, 0xD2, 0x94, a0), new SKColor(0xFF, 0x91, 0xB9, a1), new SKColor(0xFF, 0x91, 0xB9, 0) },
                    new float[] { 0f, 0.55f, 1f },
                    SKShaderTileMode.Clamp))
                {
                    fill.Shader = halo;
                    fill.Color = SKColors.White;
                    c.DrawCircle(0f, -34f, r, fill);
                    fill.Shader = null;
                }
            }

            // 2. Canonical mirrored / un-mirrored desk + real 3D rig composition.
            c.Save();
            if (mirrored) c.Scale(-1f, 1f);

            // 2a. Slanted desk + stitched mousepad + dynamic mouse cord + mini mouse + 60% mechanical keyboard.
            DrawDesk(c, minX, maxX, maxY, yOff);
            DrawMouseSide(c, s, minX, yOff);
            DrawKeyboard(c, s, yOff);

            // 2b. ONE unified real 3D pet (torso, head, ears, tail, shoulders, BOTH front arms & paws)
            // welded together in a single metaball pass so ZERO desk line or seam splits limbs from body!
            // Suppress white sticker border ONLY on the narrow below-desk belly contact strip between arms.
            armBorderClip.Reset();
            armBorderClip.FillType = SKPathFillType.EvenOdd;
            armBorderClip.AddRect(new SKRect(minX - 12f, -BongoState.OriginY - 12f, maxX + 12f, maxY + 12f));
            armBorderClip.MoveTo(-10f, BongoState.DeskY(-10f) + yOff);
            armBorderClip.LineTo(10f, BongoState.DeskY(10f) + yOff);
            armBorderClip.LineTo(10f, BongoState.DeskY(10f) + yOff + 6f);
            armBorderClip.LineTo(-10f, BongoState.DeskY(-10f) + yOff + 6f);
            armBorderClip.Close();
            petRenderer.DrawBongoUnified(c, bongoPose, BongoState.DeskY0 + yOff, BongoState.DeskSlope, armBorderClip);

            // Cute comic sweat drop beside the head on high-speed typing combos.
            double idleSec = s.TimeSec - s.LastActionTime;
            bool sleepy = idleSec > 8.0 && !s.MusicActive && s.HeldCount == 0;
            if (s.RatePerSec >= 5.2f && !sleepy)
            {
                float sy2 = -48f + (float)Math.Sin(s.TimeSec * 9.0) * 1.4f;
                c.Save();
                c.Translate(28f, sy2);
                workPath.Reset();
                workPath.MoveTo(0f, -3.5f);
                workPath.QuadTo(2.6f, 0.5f, 0f, 3.0f);
                workPath.QuadTo(-2.6f, 0.5f, 0f, -3.5f);
                workPath.Close();
                fill.Color = LmbColor;
                c.DrawPath(workPath, fill);
                stroke.Color = InkColor;
                stroke.StrokeWidth = 0.8f;
                c.DrawPath(workPath, stroke);
                c.Restore();
            }

            // 2d. Comic impact bursts & celebration sparkles.
            DrawEffects(c, s, yOff);

            c.Restore();

            // 3. Un-mirrored crisp counter pill, vector music notes / zZz & drag hint.
            if (showCounter) DrawCounterPill(c, s, mirrored, yOff, scale);
            DrawFloaters(c, s, mirrored);
            if (dragUnlocked) DrawDragHint(c, minX, scale);

            c.Restore();
        }

        void DrawDesk(SKCanvas c, float minX, float maxX, float maxY, float yOff)
        {
            c.Save();
            c.Translate(0f, yOff);

            float yL = BongoState.DeskY(minX - 2f);
            float yR = BongoState.DeskY(maxX + 2f);

            workPath.Reset();
            workPath.MoveTo(minX - 2f, yL);
            workPath.LineTo(maxX + 2f, yR);
            workPath.LineTo(maxX + 2f, maxY + 2f);
            workPath.LineTo(minX - 2f, maxY + 2f);
            workPath.Close();

            fill.Shader = deskShader;
            fill.Color = SKColors.White;
            c.DrawPath(workPath, fill);
            fill.Shader = null;

            // Sticker halo right above desk rim.
            stroke.Color = StickerColor;
            stroke.StrokeWidth = 2.4f;
            c.DrawLine(minX - 2f, yL - 1.1f, maxX + 2f, yR - 1.1f, stroke);

            // Crisp hand-drawn desk edge.
            stroke.Color = InkColor;
            stroke.StrokeWidth = 1.9f;
            c.DrawLine(minX - 2f, yL, maxX + 2f, yR, stroke);

            // Clean outer left/right desk edges.
            stroke.StrokeWidth = 1.4f;
            c.DrawLine(minX + 0.7f, BongoState.DeskY(minX + 0.7f), minX + 0.7f, maxY, stroke);
            c.DrawLine(maxX - 0.7f, BongoState.DeskY(maxX - 0.7f), maxX - 0.7f, maxY, stroke);

            c.Restore();
        }

        void DrawQuadPath(SKPath path, BongoState.Quad q)
        {
            path.Reset();
            path.MoveTo(q.TL);
            path.LineTo(q.TR);
            path.LineTo(q.BR);
            path.LineTo(q.BL);
            path.Close();
        }

        void DrawMouseSide(SKCanvas c, BongoState s, float minX, float yOff)
        {
            c.Save();
            c.Translate(0f, yOff);

            // Mousepad.
            DrawQuadPath(workPath, BongoState.Mousepad);
            fill.Color = PadFill;
            c.DrawPath(workPath, fill);
            stroke.Color = InkColor;
            stroke.StrokeWidth = 1.4f;
            c.DrawPath(workPath, stroke);

            var innerPad = new BongoState.Quad(
                BongoState.LerpQuad(BongoState.Mousepad, 0.06f, 0.08f),
                BongoState.LerpQuad(BongoState.Mousepad, 0.94f, 0.08f),
                BongoState.LerpQuad(BongoState.Mousepad, 0.94f, 0.92f),
                BongoState.LerpQuad(BongoState.Mousepad, 0.06f, 0.92f));
            DrawQuadPath(workPath, innerPad);
            c.DrawPath(workPath, dashStroke);

            SKPoint mp = BongoState.LerpQuad(BongoState.Mousepad, s.MouseU, s.MouseV);
            bool lDown = s.LmbDown || s.TimeSec < s.LmbDwell;
            bool rDown = s.RmbDown || s.TimeSec < s.RmbDwell;

            // Wireless mini mouse aligned dynamically to the shared vanishing point depth ray.
            float mouseDeg = (float)(Math.Atan2(
                BongoState.VanishingPoint.X - mp.X,
                -(BongoState.VanishingPoint.Y - mp.Y)) * 180.0 / Math.PI);

            // Mouse drop shadow.
            c.Save();
            c.Translate(mp.X + 0.8f, mp.Y + 1.6f);
            c.RotateDegrees(mouseDeg);
            fill.Color = new SKColor(0x2B, 0x25, 0x28, 42);
            c.DrawOval(0f, 0f, 8.8f, 6.6f, fill);
            c.Restore();

            // Ergonomic wireless mini mouse.
            c.Save();
            c.Translate(mp.X, mp.Y);
            c.RotateDegrees(mouseDeg);
            BuildMouseCapsule(workPath);
            fill.Color = MouseBody;
            c.DrawPath(workPath, fill);

            if (lDown || s.LmbGlow > 0.02f || rDown || s.RmbGlow > 0.02f)
            {
                c.Save();
                c.ClipPath(workPath);
                if (lDown || s.LmbGlow > 0.02f)
                {
                    fill.Color = lDown ? LmbColor : new SKColor(LmbColor.Red, LmbColor.Green, LmbColor.Blue, (byte)(s.LmbGlow * 255f));
                    c.DrawRect(new SKRect(-10f, -9f + (lDown ? 0.6f : 0f), 0f, -0.5f), fill);
                }
                if (rDown || s.RmbGlow > 0.02f)
                {
                    fill.Color = rDown ? RmbColor : new SKColor(RmbColor.Red, RmbColor.Green, RmbColor.Blue, (byte)(s.RmbGlow * 255f));
                    c.DrawRect(new SKRect(0f, -9f + (rDown ? 0.6f : 0f), 10f, -0.5f), fill);
                }
                c.Restore();
            }

            // Button seams.
            stroke.Color = InkColor;
            stroke.StrokeWidth = 0.8f;
            c.DrawLine(-8f, -0.8f, 8f, -0.8f, stroke);
            c.DrawLine(0f, -7.2f, 0f, -0.8f, stroke);

            // Scroll wheel.
            fill.Color = s.WheelGlow > 0.05f ? WheelLit : WheelIdle;
            var wRect = new SKRect(-1.1f, -5.4f, 1.1f, -1.9f);
            c.DrawRoundRect(wRect, 1.0f, 1.0f, fill);
            stroke.StrokeWidth = 0.65f;
            c.DrawRoundRect(wRect, 1.0f, 1.0f, stroke);
            float frac = s.WheelAngle - (float)Math.Floor(s.WheelAngle);
            float tickY = -4.8f + frac * 2.1f;
            stroke.Color = SKColors.White;
            stroke.StrokeWidth = 0.55f;
            c.DrawLine(-0.7f, tickY, 0.7f, tickY, stroke);

            // Outer mouse outline.
            stroke.Color = InkColor;
            stroke.StrokeWidth = 1.15f;
            c.DrawPath(workPath, stroke);
            c.Restore();

            c.Restore();
        }

        static void BuildMouseCapsule(SKPath path)
        {
            path.Reset();
            path.MoveTo(-8.0f, 1.6f);
            path.CubicTo(-8.4f, -6.0f, -4.0f, -7.2f, 0f, -7.2f);
            path.CubicTo(4.0f, -7.2f, 8.4f, -6.0f, 8.0f, 1.6f);
            path.CubicTo(7.6f, 6.0f, 4.0f, 6.8f, 0f, 6.8f);
            path.CubicTo(-4.0f, 6.8f, -7.6f, 6.0f, -8.0f, 1.6f);
            path.Close();
        }

        void DrawKeyboard(SKCanvas c, BongoState s, float yOff)
        {
            c.Save();
            c.Translate(0f, yOff);

            var outer = BongoState.KbOuter;
            workPath.Reset();
            workPath.MoveTo(outer.TL.X + 0.9f, outer.TL.Y + 2.1f);
            workPath.LineTo(outer.TR.X + 1.2f, outer.TR.Y + 2.1f);
            workPath.LineTo(outer.BR.X + 1.2f, outer.BR.Y + 2.1f);
            workPath.LineTo(outer.BL.X + 0.9f, outer.BL.Y + 2.1f);
            workPath.Close();
            fill.Color = new SKColor(0x2B, 0x25, 0x28, 52);
            c.DrawPath(workPath, fill);

            // Base lip thickness.
            workPath.Reset();
            workPath.MoveTo(outer.BL);
            workPath.LineTo(outer.BR);
            workPath.LineTo(outer.BR.X, outer.BR.Y + 2.2f);
            workPath.LineTo(outer.BL.X, outer.BL.Y + 2.2f);
            workPath.Close();
            fill.Color = KbLip;
            c.DrawPath(workPath, fill);
            stroke.Color = InkColor;
            stroke.StrokeWidth = 1.0f;
            c.DrawPath(workPath, stroke);

            // Case body.
            DrawQuadPath(workPath, outer);
            fill.Color = KbCase;
            c.DrawPath(workPath, fill);
            stroke.Color = InkColor;
            stroke.StrokeWidth = 1.4f;
            c.DrawPath(workPath, stroke);

            // Keycaps.
            for (int i = 0; i < s.Keys.Length; i++)
            {
                BongoState.KeyCap k = s.Keys[i];
                float dy = k.PressAnim * 1.0f;
                if (k.Glow > 0.05f)
                {
                    DrawQuadPath(workPath, k.Area);
                    fill.Color = new SKColor(k.Accent.Red, k.Accent.Green, k.Accent.Blue, (byte)(k.Glow * 145f));
                    c.DrawPath(workPath, fill);
                }

                if (dy < 0.85f)
                {
                    workPath.Reset();
                    workPath.MoveTo(k.Area.BL.X, k.Area.BL.Y + dy);
                    workPath.LineTo(k.Area.BR.X, k.Area.BR.Y + dy);
                    workPath.LineTo(k.Area.BR.X, k.Area.BR.Y + 0.85f);
                    workPath.LineTo(k.Area.BL.X, k.Area.BL.Y + 0.85f);
                    workPath.Close();
                    fill.Color = KeySkirt;
                    c.DrawPath(workPath, fill);
                }

                workPath.Reset();
                workPath.MoveTo(k.Area.TL.X, k.Area.TL.Y + dy);
                workPath.LineTo(k.Area.TR.X, k.Area.TR.Y + dy);
                workPath.LineTo(k.Area.BR.X, k.Area.BR.Y + dy);
                workPath.LineTo(k.Area.BL.X, k.Area.BL.Y + dy);
                workPath.Close();
                fill.Color = k.Glow > 0.15f ? k.Accent : KeyTop;
                c.DrawPath(workPath, fill);
                stroke.Color = new SKColor(0x2B, 0x25, 0x28, 175);
                stroke.StrokeWidth = 0.62f;
                c.DrawPath(workPath, stroke);
            }

            c.Restore();
        }

        void DrawEffects(SKCanvas c, BongoState s, float yOff)
        {
            c.Save();
            c.Translate(0f, yOff);

            for (int i = 0; i < s.Impacts.Length; i++)
            {
                BongoState.Impact imp = s.Impacts[i];
                if (!imp.Active) continue;
                float p = imp.Age / imp.Life;
                byte a = (byte)Math.Max(0, (int)((1f - p) * 255f));
                c.Save();
                c.Translate(imp.X, imp.Y);
                c.RotateDegrees(imp.Rot * 57.2958f);
                stroke.Color = new SKColor(imp.Color.Red, imp.Color.Green, imp.Color.Blue, a);
                stroke.StrokeWidth = 1.15f;
                float r0 = (4.0f + p * 4.2f) * imp.Scale;
                float r1 = (7.2f + p * 6.0f) * imp.Scale;
                float[] angles = { -2.35f, -1.57f, -0.78f };
                for (int k = 0; k < angles.Length; k++)
                {
                    float cs = (float)Math.Cos(angles[k]), sn = (float)Math.Sin(angles[k]);
                    c.DrawLine(cs * r0, sn * r0, cs * r1, sn * r1, stroke);
                }
                c.Restore();
            }

            for (int i = 0; i < s.Sparkles.Length; i++)
            {
                BongoState.Sparkle sp = s.Sparkles[i];
                if (!sp.Active) continue;
                float p = sp.Age / sp.Life;
                byte a = (byte)Math.Max(0, (int)((1f - p) * 255f));
                float r = 1.9f * (1f - p * 0.4f);
                c.Save();
                c.Translate(sp.X, sp.Y);
                c.RotateDegrees(p * 172f);
                workPath.Reset();
                workPath.MoveTo(0f, -r);
                workPath.LineTo(r * 0.35f, -r * 0.35f);
                workPath.LineTo(r, 0f);
                workPath.LineTo(r * 0.35f, r * 0.35f);
                workPath.LineTo(0f, r);
                workPath.LineTo(-r * 0.35f, r * 0.35f);
                workPath.LineTo(-r, 0f);
                workPath.LineTo(-r * 0.35f, -r * 0.35f);
                workPath.Close();
                fill.Color = new SKColor(sp.Color.Red, sp.Color.Green, sp.Color.Blue, a);
                c.DrawPath(workPath, fill);
                c.Restore();
            }

            c.Restore();
        }

        void DrawVectorNote(SKCanvas c, float x, float y, float size, int glyph, SKColor col, byte a)
        {
            float sc = size / 18f;
            c.Save();
            c.Translate(x, y);
            c.Scale(sc, sc);
            var haloCol = new SKColor(0xFF, 0xFF, 0xFF, a);
            var fillCol = new SKColor(col.Red, col.Green, col.Blue, a);
            if (glyph == 0)
            {
                stroke.Color = haloCol; stroke.StrokeWidth = 5.4f;
                c.DrawLine(2f, 4f, 2f, -10f, stroke);
                workPath.Reset();
                workPath.MoveTo(2f, -10f);
                workPath.QuadTo(10f, -8f, 8.5f, -1.5f);
                c.DrawPath(workPath, stroke);
                fill.Color = haloCol;
                c.DrawOval(-3.5f, 5.5f, 6.2f, 4.8f, fill);

                stroke.Color = fillCol; stroke.StrokeWidth = 2.6f;
                c.DrawLine(2f, 4f, 2f, -10f, stroke);
                c.DrawPath(workPath, stroke);
                fill.Color = fillCol;
                c.DrawOval(-3.5f, 5.5f, 4.6f, 3.3f, fill);
            }
            else
            {
                stroke.Color = haloCol; stroke.StrokeWidth = 5.2f;
                c.DrawLine(-4f, 5f, -4f, -8f, stroke);
                c.DrawLine(7f, 3f, 7f, -10f, stroke);
                c.DrawLine(-4f, -8f, 7f, -10f, stroke);
                fill.Color = haloCol;
                c.DrawOval(-8f, 6f, 5.8f, 4.5f, fill);
                c.DrawOval(3f, 4f, 5.8f, 4.5f, fill);

                stroke.Color = fillCol; stroke.StrokeWidth = 2.5f;
                c.DrawLine(-4f, 5f, -4f, -8f, stroke);
                c.DrawLine(7f, 3f, 7f, -10f, stroke);
                c.DrawLine(-4f, -8f, 7f, -10f, stroke);
                fill.Color = fillCol;
                c.DrawOval(-8f, 6f, 4.3f, 3.1f, fill);
                c.DrawOval(3f, 4f, 4.3f, 3.1f, fill);
            }
            c.Restore();
        }

        void DrawFloaters(SKCanvas c, BongoState s, bool mirrored)
        {
            for (int i = 0; i < s.Floaters.Length; i++)
            {
                BongoState.Floater f = s.Floaters[i];
                if (!f.Active) continue;
                float p = f.Age / f.Life;
                float af = p < 0.18f ? p / 0.18f : Math.Max(0f, 1f - (p - 0.18f) / 0.82f);
                byte a = (byte)Math.Max(0, Math.Min(255, (int)(af * 255f)));
                float dx = mirrored ? -f.X : f.X;
                if (f.IsNote)
                {
                    DrawVectorNote(c, dx, f.Y, f.Size, f.Glyph % 2, f.Color, a);
                }
                else
                {
                    string glyph = f.Glyph == 0 ? "z" : "Z";
                    SKFont font = f.Size >= 7.8f ? zFontBig : zFontSmall;
                    textHalo.Color = new SKColor(0xFF, 0xFF, 0xFF, a);
                    c.DrawText(glyph, dx, f.Y + 2f, SKTextAlign.Center, font, textHalo);
                    textPaint.Color = new SKColor(0x6D, 0x5E, 0x6B, a);
                    c.DrawText(glyph, dx, f.Y + 2f, SKTextAlign.Center, font, textPaint);
                }
            }
        }

        void DrawCounterPill(SKCanvas c, BongoState s, bool mirrored, float yOff, float renderScale)
        {
            float legibility = Math.Max(1f, Math.Min(1.55f, 1.42f / Math.Max(0.65f, renderScale)));
            float cx = mirrored ? -BongoState.CounterCX : BongoState.CounterCX;
            float popScale = (1f + (float)Math.Sin(s.CounterPop * Math.PI) * 0.13f) * legibility;
            string text = s.TapCount.ToString("N0", CultureInfo.InvariantCulture);
            float w = Math.Max(34f, 16f + text.Length * 4.3f);
            float h = 11.4f;
            float maxY = BongoState.LogicalH - BongoState.OriginY;
            float cy = Math.Min(BongoState.CounterCY + yOff * 0.5f, maxY - h * legibility * 0.5f - 1.0f);

            c.Save();
            c.Translate(cx, cy);
            c.Scale(popScale, popScale);

            var shadowRect = new SKRect(-w * 0.5f + 0.4f, -h * 0.5f + 1.0f, w * 0.5f + 0.4f, h * 0.5f + 1.0f);
            fill.Color = new SKColor(0x2B, 0x25, 0x28, 42);
            c.DrawRoundRect(shadowRect, h * 0.5f, h * 0.5f, fill);

            var pillRect = new SKRect(-w * 0.5f, -h * 0.5f, w * 0.5f, h * 0.5f);
            fill.Color = SKColors.White;
            c.DrawRoundRect(pillRect, h * 0.5f, h * 0.5f, fill);
            stroke.Color = InkColor;
            stroke.StrokeWidth = 1.15f;
            c.DrawRoundRect(pillRect, h * 0.5f, h * 0.5f, stroke);

            // Cute tiny pink paw icon on left.
            float px = -w * 0.5f + 6.8f;
            fill.Color = PinkBean;
            c.DrawOval(px, 0.9f, 1.9f, 1.4f, fill);
            c.DrawCircle(px - 1.9f, -1.2f, 0.8f, fill);
            c.DrawCircle(px, -1.9f, 0.85f, fill);
            c.DrawCircle(px + 1.9f, -1.2f, 0.8f, fill);

            textPaint.Color = InkColor;
            c.DrawText(text, w * 0.5f - 4.8f, 2.1f, SKTextAlign.Right, counterFont, textPaint);
            c.Restore();
        }

        void DrawDragHint(SKCanvas c, float minX, float renderScale)
        {
            float legibility = Math.Max(1f, Math.Min(1.55f, 1.42f / Math.Max(0.65f, renderScale)));
            c.Save();
            c.Translate(minX + 4f, -BongoState.OriginY + 4f);
            c.Scale(legibility, legibility);
            var r = new SKRect(0f, 0f, 42f, 10.5f);
            fill.Color = new SKColor(0x2B, 0x25, 0x28, 200);
            c.DrawRoundRect(r, 5.2f, 5.2f, fill);
            stroke.Color = new SKColor(0xFF, 0xFF, 0xFF, 180);
            stroke.StrokeWidth = 0.55f;
            c.DrawRoundRect(r, 5.2f, 5.2f, stroke);
            textPaint.Color = SKColors.White;
            c.DrawText("拖动调整位置", r.MidX, r.MidY + 1.9f, SKTextAlign.Center, chipFont, textPaint);
            c.Restore();
        }

        public void Dispose()
        {
            fill.Dispose();
            stroke.Dispose();
            dashStroke.Dispose();
            stitchDash.Dispose();
            textPaint.Dispose();
            textHalo.Dispose();
            workPath.Dispose();
            deskBackClip.Dispose();
            armBorderClip.Dispose();
            counterFont.Dispose();
            chipFont.Dispose();
            zFontSmall.Dispose();
            zFontBig.Dispose();
            deskShader.Dispose();
            if (monoType != SKTypeface.Default) monoType.Dispose();
            if (uiType != SKTypeface.Default) uiType.Dispose();
        }
    }
}
