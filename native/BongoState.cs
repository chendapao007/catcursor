using System;
using System.Drawing;
using SkiaSharp;

namespace CatCursorLite
{
    // Core BongoCat Mver (Option A: Keyboard + Mouse sync) state machine and 2.5D layout.
    // Coordinates live directly in Renderer.cs orthographic model units (OriginX=94, OriginY=94,
    // fitting cleanly inside Renderer's 216x174 metaball grid with zero clipping).
    // Zero heap allocations in Step(), OnKeyDown(), OnKeyUp(), and OnMouseMove().
    sealed class BongoState
    {
        public const float LogicalW = 188f;
        public const float LogicalH = 140f;
        public const float OriginX = 94f;
        public const float OriginY = 94f;
        public const float DeskY0 = -6f;
        public const float DeskSlope = 0.11f;

        public static float DeskY(float mx) { return DeskY0 + mx * DeskSlope; }

        public struct Quad
        {
            public SKPoint TL, TR, BR, BL;
            public Quad(SKPoint tl, SKPoint tr, SKPoint br, SKPoint bl)
            {
                TL = tl; TR = tr; BR = br; BL = bl;
            }
        }

        public struct KeyCap
        {
            public int Row;
            public float U0, U1, V0, V1;
            public float CX, CY;
            public Quad Area;
            public SKColor Accent;
            public float PressAnim;
            public float Glow;
            public double DwellUntil;
            public bool Held;
        }

        public struct Impact
        {
            public bool Active;
            public float X, Y, Age, Life, Rot, Scale;
            public SKColor Color;
        }

        public struct Sparkle
        {
            public bool Active;
            public float X, Y, VX, VY, Age, Life;
            public SKColor Color;
        }

        public struct Floater
        {
            public bool Active;
            public bool IsNote;
            public float X, Y, VX, VY, Age, Life, Size;
            public int Glyph;
            public SKColor Color;
        }

        // Shared 1-point vanishing point for desk, mousepad, keyboard, keycaps and wireless mouse.
        // Desk edge basis: theta = atan(DeskSlope) = +6.28 deg.
        const float DeskUX = 0.99400f, DeskUY = 0.10934f;
        const float DeskVX = -0.10934f, DeskVY = 0.99400f;
        const float VanishingDepth = 260f;
        public static readonly SKPoint VanishingPoint = new SKPoint(
            -DeskVX * VanishingDepth,
            DeskY0 - DeskVY * VanishingDepth
        );

        public static SKPoint ProjectDesk(float s, float t)
        {
            float p0x = s * DeskUX;
            float p0y = DeskY0 + s * DeskUY;
            float k = 1f + t / VanishingDepth;
            return new SKPoint(
                VanishingPoint.X + (p0x - VanishingPoint.X) * k,
                VanishingPoint.Y + (p0y - VanishingPoint.Y) * k
            );
        }

        // Perspective quads strictly projected from the single shared vanishing point.
        // Every top/bottom edge is parallel to the desk edge (+6.28 deg) and every depth edge
        // (mousepad L/R, keyboard L/R, keycap columns) converges to VanishingPoint.
        public static readonly Quad Mousepad = new Quad(
            ProjectDesk(-69f, 6f),
            ProjectDesk(-20f, 6f),
            ProjectDesk(-20f, 36f),
            ProjectDesk(-69f, 36f)
        );

        public static readonly Quad KbOuter = new Quad(
            ProjectDesk(15f, 6f),
            ProjectDesk(73f, 6f),
            ProjectDesk(73f, 35f),
            ProjectDesk(15f, 35f)
        );

        public static readonly Quad KbInner = new Quad(
            LerpQuad(KbOuter, 0.035f, 0.08f),
            LerpQuad(KbOuter, 0.965f, 0.08f),
            LerpQuad(KbOuter, 0.965f, 0.91f),
            LerpQuad(KbOuter, 0.035f, 0.91f)
        );

        public const float CounterCX = -7f;
        public const float CounterCY = 35.5f;
        public const float PawHoverX = 42f;
        public const float PawHoverY = -2f;

        public readonly KeyCap[] Keys;
        readonly int[] vkeyToKey = new int[256];
        readonly bool[] heldVKeys = new bool[256];
        readonly int[] heldVKeyCap = new int[256];
        int heldCount;

        // Rolling 6s tap ring buffer for zero-alloc APM calculation.
        readonly double[] tapRing = new double[256];
        int tapHead, tapTail;

        // Fixed-capacity particle pools (zero per-frame allocations).
        public readonly Impact[] Impacts = new Impact[24];
        public readonly Sparkle[] Sparkles = new Sparkle[32];
        public readonly Floater[] Floaters = new Floater[20];
        int impactCursor, sparkleCursor, floaterCursor;

        // Deterministic lightweight RNG (LCG) for zero allocation.
        uint rngState = 0x5EEDB060u;

        public long TapCount;
        public float CounterPop;
        public int Apm;
        public float RatePerSec;
        public double TimeSec;
        public double LastActionTime;

        // Mouse tracking normalized on mousepad.
        public float MouseTargetU = 0.52f, MouseTargetV = 0.52f;
        public float MouseU = 0.52f, MouseV = 0.52f;
        public bool LmbDown, RmbDown;
        public float LmbGlow, RmbGlow, WheelGlow, WheelAngle;
        public double LmbDwell, RmbDwell;

        // Slapping paw state (viewer-RIGHT, cat's left front paw).
        public int ActiveKeyIdx = -1;
        public double PawDwellUntil;
        public float PawTargetX = 44f, PawTargetY = 18f;
        public float PawCurX = 44f, PawCurY = 18f;
        public float PawDownAmt;

        // Secondary spring physics (in model units).
        public float HeadBob, HeadBobVel;
        public float EarBounce, EarBounceVel;
        public float DeskDip, DeskDipVel;
        public float BlinkTimer = 2.6f, BlinkAmt;

        // Music & idle state.
        public bool MusicActive;
        public float MusicBeatPulse;
        double zTimer, noteCooldown;
        bool musicWasHigh;

        public int HeldCount { get { return heldCount; } }

        public bool SlowIdle
        {
            get
            {
                if (MusicActive || heldCount > 0 || LmbDown || RmbDown) return false;
                if (TimeSec - LastActionTime < 1.2) return false;
                if (CounterPop > 0.01f || LmbGlow > 0.01f || RmbGlow > 0.01f || WheelGlow > 0.01f) return false;
                if (PawDownAmt > 0.01f || Math.Abs(HeadBob) > 0.04f || Math.Abs(DeskDip) > 0.04f) return false;
                for (int i = 0; i < Impacts.Length; i++) if (Impacts[i].Active) return false;
                for (int i = 0; i < Sparkles.Length; i++) if (Sparkles[i].Active) return false;
                for (int i = 0; i < Floaters.Length; i++) if (Floaters[i].Active) return false;
                return true;
            }
        }

        public static SKPoint LerpQuad(Quad q, float u, float v)
        {
            float tx = q.TL.X + (q.TR.X - q.TL.X) * u;
            float ty = q.TL.Y + (q.TR.Y - q.TL.Y) * u;
            float bx = q.BL.X + (q.BR.X - q.BL.X) * u;
            float by = q.BL.Y + (q.BR.Y - q.BL.Y) * u;
            return new SKPoint(tx + (bx - tx) * v, ty + (by - ty) * v);
        }

        struct KeyDef
        {
            public float W;
            public uint Color;
            public int[] VKs;
            public KeyDef(float w, uint color, params int[] vks)
            {
                W = w; Color = color; VKs = vks;
            }
        }

        static SKColor Hex(uint rgb)
        {
            return new SKColor((byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF));
        }

        public BongoState()
        {
            for (int i = 0; i < vkeyToKey.Length; i++) vkeyToKey[i] = -1;

            KeyDef[][] rows = new KeyDef[][]
            {
                new KeyDef[] {
                    new KeyDef(1f, 0x7AD7FF, 0x31, 0x61), // 1
                    new KeyDef(1f, 0x7AD7FF, 0x32, 0x62), // 2
                    new KeyDef(1f, 0x7AD7FF, 0x33, 0x63), // 3
                    new KeyDef(1f, 0xFFA6C1, 0x34, 0x64), // 4
                    new KeyDef(1f, 0xFFA6C1, 0x35, 0x65), // 5
                    new KeyDef(1f, 0xFFE082, 0x36, 0x66), // 6
                    new KeyDef(1f, 0xFFE082, 0x37, 0x67), // 7
                    new KeyDef(1f, 0x9BF6C6, 0x38, 0x68), // 8
                    new KeyDef(1f, 0x9BF6C6, 0x39, 0x69), // 9
                    new KeyDef(1f, 0xC7A6FF, 0x30, 0x60), // 0
                    new KeyDef(2f, 0xFF9BB3, 0x08, 0x2E, 0xBD, 0xBB) // Backspace, Delete, -, =
                },
                new KeyDef[] {
                    new KeyDef(1.15f, 0x7AD7FF, 0x51, 0x09, 0x1B), // Q, Tab, Esc
                    new KeyDef(1f, 0x7AD7FF, 0x57), // W
                    new KeyDef(1f, 0xFFA6C1, 0x45), // E
                    new KeyDef(1f, 0xFFA6C1, 0x52), // R
                    new KeyDef(1f, 0xFFE082, 0x54), // T
                    new KeyDef(1f, 0xFFE082, 0x59), // Y
                    new KeyDef(1f, 0x9BF6C6, 0x55), // U
                    new KeyDef(1f, 0x9BF6C6, 0x49), // I
                    new KeyDef(1f, 0xC7A6FF, 0x4F), // O
                    new KeyDef(1.35f, 0xC7A6FF, 0x50, 0xDB, 0xDD, 0xDC), // P, [ ] \
                    new KeyDef(1.5f, 0xFFE082, 0x0D) // Enter
                },
                new KeyDef[] {
                    new KeyDef(1.3f, 0x7AD7FF, 0x41, 0x14), // A, Caps
                    new KeyDef(1f, 0x7AD7FF, 0x53), // S
                    new KeyDef(1f, 0xFFA6C1, 0x44), // D
                    new KeyDef(1f, 0xFFA6C1, 0x46), // F
                    new KeyDef(1f, 0xFFE082, 0x47), // G
                    new KeyDef(1f, 0xFFE082, 0x48), // H
                    new KeyDef(1f, 0x9BF6C6, 0x4A), // J
                    new KeyDef(1f, 0x9BF6C6, 0x4B), // K
                    new KeyDef(1.4f, 0xC7A6FF, 0x4C, 0xBA, 0xDE), // L, ; '
                    new KeyDef(2.3f, 0xFF9BB3, 0xA1, 0x26) // RShift, Up
                },
                new KeyDef[] {
                    new KeyDef(1.6f, 0xC7A6FF, 0x10, 0xA0, 0x11, 0xA2, 0x12, 0xA4, 0x5B), // LShift/Ctrl/Alt/Win
                    new KeyDef(1f, 0x7AD7FF, 0x5A), // Z
                    new KeyDef(1f, 0xFFA6C1, 0x58), // X
                    new KeyDef(1f, 0xFFE082, 0x43), // C
                    new KeyDef(3.1f, 0x7AD7FF, 0x20), // Space
                    new KeyDef(1f, 0x9BF6C6, 0x56), // V
                    new KeyDef(1f, 0x9BF6C6, 0x42), // B
                    new KeyDef(1f, 0xC7A6FF, 0x4E), // N
                    new KeyDef(2.3f, 0xFF9BB3, 0x4D, 0xBC, 0xBE, 0xBF, 0x25, 0x28, 0x27, 0xA3, 0xA5, 0x5C) // M, , . / Arrows, RMod
                }
            };

            int total = 0;
            for (int r = 0; r < rows.Length; r++) total += rows[r].Length;
            Keys = new KeyCap[total];

            const float gapU = 0.012f, gapV = 0.036f;
            int idx = 0;
            for (int r = 0; r < rows.Length; r++)
            {
                KeyDef[] row = rows[r];
                float totalW = 0f;
                for (int i = 0; i < row.Length; i++) totalW += row[i].W;
                float cursorU = 0f;
                float v0 = r / (float)rows.Length + gapV * 0.5f;
                float v1 = (r + 1) / (float)rows.Length - gapV * 0.5f;
                for (int i = 0; i < row.Length; i++)
                {
                    KeyDef def = row[i];
                    float u0 = cursorU / totalW + gapU * 0.35f;
                    float u1 = (cursorU + def.W) / totalW - gapU * 0.35f;
                    cursorU += def.W;
                    SKPoint c = LerpQuad(KbInner, (u0 + u1) * 0.5f, (v0 + v1) * 0.5f);
                    Keys[idx] = new KeyCap
                    {
                        Row = r,
                        U0 = u0, U1 = u1, V0 = v0, V1 = v1,
                        CX = c.X, CY = c.Y,
                        Area = new Quad(
                            LerpQuad(KbInner, u0, v0),
                            LerpQuad(KbInner, u1, v0),
                            LerpQuad(KbInner, u1, v1),
                            LerpQuad(KbInner, u0, v1)
                        ),
                        Accent = Hex(def.Color)
                    };
                    for (int k = 0; k < def.VKs.Length; k++)
                    {
                        int vk = def.VKs[k];
                        if (vk >= 0 && vk < 256) vkeyToKey[vk] = idx;
                    }
                    idx++;
                }
            }

            for (int i = 0; i < 256; i++) heldVKeyCap[i] = -1;
        }

        float NextRand()
        {
            rngState = unchecked(rngState * 1664525u + 1013904223u);
            return (rngState >> 8) / 16777216f;
        }

        public int ResolveKeyIndex(ushort vkey, ushort makeCode, bool isE0)
        {
            if (vkey == 0x10) vkey = (makeCode == 0x36) ? (ushort)0xA1 : (ushort)0xA0;
            else if (vkey == 0x11) vkey = isE0 ? (ushort)0xA3 : (ushort)0xA2;
            else if (vkey == 0x12) vkey = isE0 ? (ushort)0xA5 : (ushort)0xA4;

            if (vkey < 256 && vkeyToKey[vkey] >= 0) return vkeyToKey[vkey];
            uint h = (uint)(vkey * 2654435761u) ^ (uint)(makeCode * 40503u);
            return (int)(h % (uint)Keys.Length);
        }

        void RegisterTap(float x, float y, SKColor col, bool isClick, double now)
        {
            TapCount++;
            CounterPop = 1f;
            LastActionTime = now;

            tapRing[tapHead] = now;
            tapHead = (tapHead + 1) & 255;
            if (tapHead == tapTail) tapTail = (tapTail + 1) & 255;

            HeadBobVel += isClick ? 12f : 19f;
            EarBounceVel += isClick ? 3.2f : 5.2f;
            DeskDipVel += isClick ? 7.5f : 12f;

            Impacts[impactCursor] = new Impact
            {
                Active = true,
                X = x,
                Y = y,
                Age = 0f,
                Life = 0.22f,
                Rot = (NextRand() - 0.5f) * 0.45f,
                Scale = isClick ? 0.80f : 1.0f,
                Color = col
            };
            impactCursor = (impactCursor + 1) % Impacts.Length;

            if (TapCount % 50 == 0)
            {
                for (int i = 0; i < 10; i++)
                {
                    float a = (float)(Math.PI * 2.0 * i / 10.0) + NextRand() * 0.3f;
                    float spd = 12f + NextRand() * 18f;
                    Sparkles[sparkleCursor] = new Sparkle
                    {
                        Active = true,
                        X = CounterCX + (NextRand() - 0.5f) * 16f,
                        Y = CounterCY,
                        VX = (float)Math.Cos(a) * spd,
                        VY = (float)Math.Sin(a) * spd - 8f,
                        Age = 0f,
                        Life = 0.65f + NextRand() * 0.25f,
                        Color = (i % 2 == 0) ? new SKColor(0xFF, 0xD1, 0x66) : new SKColor(0xFF, 0x9B, 0xB3)
                    };
                    sparkleCursor = (sparkleCursor + 1) % Sparkles.Length;
                }
            }
        }

        public bool OnKeyDown(ushort vkey, ushort makeCode, bool isE0, double now)
        {
            int slot = vkey & 255;
            if (vkey == 0x10) slot = (makeCode == 0x36) ? 0xA1 : 0xA0;
            else if (vkey == 0x11) slot = isE0 ? 0xA3 : 0xA2;
            else if (vkey == 0x12) slot = isE0 ? 0xA5 : 0xA4;

            int keyIdx = ResolveKeyIndex(vkey, makeCode, isE0);
            if (heldVKeys[slot])
            {
                if (Keys[keyIdx].Glow < 0.72f) Keys[keyIdx].Glow = 0.72f;
                LastActionTime = now;
                return false;
            }

            heldVKeys[slot] = true;
            heldVKeyCap[slot] = keyIdx;
            heldCount++;

            Keys[keyIdx].Held = true;
            Keys[keyIdx].Glow = 1f;
            Keys[keyIdx].DwellUntil = now + 0.06;

            ActiveKeyIdx = keyIdx;
            PawTargetX = Keys[keyIdx].CX;
            PawTargetY = Keys[keyIdx].CY;
            PawDwellUntil = now + 0.052;

            RegisterTap(Keys[keyIdx].CX, Keys[keyIdx].CY - 1f, Keys[keyIdx].Accent, false, now);
            return true;
        }

        public void OnKeyUp(ushort vkey, ushort makeCode, bool isE0, double now)
        {
            int slot = vkey & 255;
            if (vkey == 0x10) slot = (makeCode == 0x36) ? 0xA1 : 0xA0;
            else if (vkey == 0x11) slot = isE0 ? 0xA3 : 0xA2;
            else if (vkey == 0x12) slot = isE0 ? 0xA5 : 0xA4;

            if (!heldVKeys[slot]) return;
            int cap = heldVKeyCap[slot];
            heldVKeys[slot] = false;
            heldVKeyCap[slot] = -1;
            if (heldCount > 0) heldCount--;

            if (cap >= 0 && cap < Keys.Length)
            {
                bool stillHeld = false;
                for (int i = 0; i < 256; i++)
                {
                    if (heldVKeys[i] && heldVKeyCap[i] == cap) { stillHeld = true; break; }
                }
                Keys[cap].Held = stillHeld;
                if (ActiveKeyIdx == cap)
                {
                    int nextCap = -1;
                    for (int i = 255; i >= 0; i--)
                    {
                        if (heldVKeys[i] && heldVKeyCap[i] >= 0) { nextCap = heldVKeyCap[i]; break; }
                    }
                    ActiveKeyIdx = nextCap;
                    if (nextCap >= 0)
                    {
                        PawTargetX = Keys[nextCap].CX;
                        PawTargetY = Keys[nextCap].CY;
                    }
                }
            }
        }

        public void OnMouseMove(Point cursor, Rectangle screenArea, bool mirrored)
        {
            if (screenArea.Width <= 0 || screenArea.Height <= 0) return;
            float nx = (cursor.X - screenArea.Left) / (float)screenArea.Width;
            float ny = (cursor.Y - screenArea.Top) / (float)screenArea.Height;
            if (nx < 0f) nx = 0f; else if (nx > 1f) nx = 1f;
            if (ny < 0f) ny = 0f; else if (ny > 1f) ny = 1f;
            if (mirrored) nx = 1f - nx;
            MouseTargetU = 0.14f + nx * 0.72f;
            MouseTargetV = 0.16f + ny * 0.68f;
        }

        public bool OnMouseDown(string logicalButton, double now)
        {
            SKPoint mp = LerpQuad(Mousepad, MouseU, MouseV);
            if (logicalButton == "L")
            {
                LmbDown = true;
                LmbGlow = 1f;
                LmbDwell = now + 0.065;
                RegisterTap(mp.X - 3f, mp.Y - 2f, new SKColor(0x79, 0xD2, 0xFF), true, now);
                return true;
            }
            if (logicalButton == "R")
            {
                RmbDown = true;
                RmbGlow = 1f;
                RmbDwell = now + 0.065;
                RegisterTap(mp.X + 3f, mp.Y - 2f, new SKColor(0xFF, 0x9B, 0xB3), true, now);
                return true;
            }
            return false;
        }

        public void OnMouseUp(string logicalButton)
        {
            if (logicalButton == "L") LmbDown = false;
            else if (logicalButton == "R") RmbDown = false;
        }

        public void OnWheel(int delta, double now)
        {
            WheelGlow = 1f;
            WheelAngle += (delta < 0 ? 1f : -1f) * 0.9f;
            LastActionTime = now;
            HeadBobVel += 5f;
        }

        public void ClearHeld()
        {
            for (int i = 0; i < 256; i++) { heldVKeys[i] = false; heldVKeyCap[i] = -1; }
            heldCount = 0;
            for (int i = 0; i < Keys.Length; i++) Keys[i].Held = false;
            ActiveKeyIdx = -1;
            LmbDown = false;
            RmbDown = false;
        }

        public void ResetCounter()
        {
            TapCount = 0;
            CounterPop = 1f;
            tapHead = tapTail = 0;
            Apm = 0;
            RatePerSec = 0f;
        }

        public void SpawnMusicNote()
        {
            float side = NextRand() < 0.5f ? -1f : 1f;
            int g = (int)(NextRand() * 3f);
            SKColor col = g == 0 ? new SKColor(0xFF, 0x8F, 0xB1)
                : g == 1 ? new SKColor(0x7A, 0xD7, 0xFF)
                : new SKColor(0xFF, 0xD1, 0x66);
            Floaters[floaterCursor] = new Floater
            {
                Active = true,
                IsNote = true,
                X = side * (34f + NextRand() * 12f),
                Y = -44f - NextRand() * 14f,
                VX = side * (4f + NextRand() * 5f),
                VY = -(8f + NextRand() * 6f),
                Age = 0f,
                Life = 1.85f,
                Size = 7.5f + NextRand() * 2.5f,
                Glyph = g,
                Color = col
            };
            floaterCursor = (floaterCursor + 1) % Floaters.Length;
        }

        public void SpawnZzz()
        {
            Floaters[floaterCursor] = new Floater
            {
                Active = true,
                IsNote = false,
                X = 34f + (NextRand() - 0.5f) * 5f,
                Y = -58f,
                VX = 4.5f + NextRand() * 2.0f,
                VY = -8f,
                Age = 0f,
                Life = 2.1f,
                Size = 6.5f + NextRand() * 2.5f,
                Glyph = NextRand() < 0.5f ? 0 : 1,
                Color = new SKColor(0x6D, 0x5E, 0x6B)
            };
            floaterCursor = (floaterCursor + 1) % Floaters.Length;
        }

        public void Step(double now, double dt, bool musicActive, float musicBeatPulse)
        {
            float fdt = (float)Math.Min(0.05, Math.Max(0.001, dt));
            TimeSec = now;
            if (LastActionTime <= 0.0 && now > 0.0) LastActionTime = now;

            while (tapTail != tapHead && now - tapRing[tapTail] > 6.0)
                tapTail = (tapTail + 1) & 255;
            int count6s = (tapHead - tapTail) & 255;
            Apm = count6s * 10;
            RatePerSec = count6s / 6f;

            float mFollow = 1f - (float)Math.Exp(-fdt / 0.025f);
            MouseU += (MouseTargetU - MouseU) * mFollow;
            MouseV += (MouseTargetV - MouseV) * mFollow;

            LmbGlow = Math.Max(0f, LmbGlow - fdt * 4.2f);
            RmbGlow = Math.Max(0f, RmbGlow - fdt * 4.2f);
            WheelGlow = Math.Max(0f, WheelGlow - fdt * 3.0f);
            CounterPop = Math.Max(0f, CounterPop - fdt * 7.5f);

            float kFollow = 1f - (float)Math.Exp(-fdt / 0.022f);
            for (int i = 0; i < Keys.Length; i++)
            {
                bool down = Keys[i].Held || now < Keys[i].DwellUntil;
                float target = down ? 1f : 0f;
                Keys[i].PressAnim += (target - Keys[i].PressAnim) * kFollow;
                if (!down) Keys[i].Glow = Math.Max(0f, Keys[i].Glow - fdt * 4.4f);
            }

            bool pawWantDown = ActiveKeyIdx >= 0 || now < PawDwellUntil;
            float pawTau = pawWantDown ? 0.012f : 0.036f;
            float pawTarget = pawWantDown ? 1f : 0f;
            PawDownAmt += (pawTarget - PawDownAmt) * (1f - (float)Math.Exp(-fdt / pawTau));

            float pFollow = 1f - (float)Math.Exp(-fdt / 0.018f);
            PawCurX += (PawTargetX - PawCurX) * pFollow;
            PawCurY += (PawTargetY - PawCurY) * pFollow;

            HeadBobVel += (-180f * HeadBob - 18f * HeadBobVel) * fdt;
            HeadBob = Math.Max(-2f, Math.Min(3.5f, HeadBob + HeadBobVel * fdt));

            EarBounceVel += (-210f * EarBounce - 14f * EarBounceVel) * fdt;
            EarBounce = Math.Max(-0.22f, Math.Min(0.28f, EarBounce + EarBounceVel * fdt));

            DeskDipVel += (-260f * DeskDip - 22f * DeskDipVel) * fdt;
            DeskDip = Math.Max(-0.5f, Math.Min(1.2f, DeskDip + DeskDipVel * fdt));

            BlinkTimer -= fdt;
            if (BlinkTimer <= 0f) BlinkTimer = 2.8f + NextRand() * 2.8f;
            if (BlinkTimer > 0f && BlinkTimer < 0.14f)
                BlinkAmt = (float)Math.Sin((BlinkTimer / 0.14f) * Math.PI);
            else
                BlinkAmt = 0f;

            MusicActive = musicActive;
            noteCooldown = Math.Max(0.0, noteCooldown - fdt);
            if (musicActive)
            {
                float targetPulse = Math.Max(0f, Math.Min(1.2f, musicBeatPulse));
                MusicBeatPulse += (targetPulse - MusicBeatPulse) * (1f - (float)Math.Exp(-fdt / 0.045f));
                bool isHigh = targetPulse > 0.58f;
                if (isHigh && !musicWasHigh && noteCooldown <= 0.0)
                {
                    HeadBobVel += 11f;
                    EarBounceVel += 3.0f;
                    SpawnMusicNote();
                    noteCooldown = 0.42;
                }
                musicWasHigh = isHigh;
            }
            else
            {
                MusicBeatPulse = Math.Max(0f, MusicBeatPulse - fdt * 5f);
                musicWasHigh = false;
            }

            double idleSec = now - LastActionTime;
            if (idleSec > 8.0 && !musicActive && heldCount == 0)
            {
                zTimer += fdt;
                if (zTimer >= 1.15)
                {
                    zTimer = 0.0;
                    SpawnZzz();
                }
            }
            else
            {
                zTimer = 0.0;
            }

            for (int i = 0; i < Impacts.Length; i++)
            {
                if (!Impacts[i].Active) continue;
                Impacts[i].Age += fdt;
                if (Impacts[i].Age >= Impacts[i].Life) Impacts[i].Active = false;
            }
            for (int i = 0; i < Sparkles.Length; i++)
            {
                if (!Sparkles[i].Active) continue;
                Sparkles[i].Age += fdt;
                Sparkles[i].X += Sparkles[i].VX * fdt;
                Sparkles[i].Y += Sparkles[i].VY * fdt;
                Sparkles[i].VY += 36f * fdt;
                if (Sparkles[i].Age >= Sparkles[i].Life) Sparkles[i].Active = false;
            }
            for (int i = 0; i < Floaters.Length; i++)
            {
                if (!Floaters[i].Active) continue;
                Floaters[i].Age += fdt;
                Floaters[i].X += (Floaters[i].VX + (float)Math.Sin(Floaters[i].Age * 3.8f) * 3.8f) * fdt;
                Floaters[i].Y += Floaters[i].VY * fdt;
                if (Floaters[i].Age >= Floaters[i].Life) Floaters[i].Active = false;
            }
        }
    }

    // Drives our REAL existing 3D procedural skeleton (Motion.J[0..42]) to sit behind the
    // Bongo desk and operate the mini mouse & 60% mechanical keyboard with its real front paws.
    sealed partial class Motion
    {
        static Joint BongoScreenTo3D(float sx, float sy, float yHeight)
        {
            const float S = 0.3746066f, C = 0.92718385f;
            return new Joint(sx, yHeight, (sy + yHeight * C) / S);
        }

        public void PoseBongo(BongoState bs, double now, double dt)
        {
            const float S = 0.3746066f, C = 0.92718385f;
            bongoPoseActive = true;
            Lift = 0;
            Stars = 0;
            Attention = 1f;
            if (Meow > 0)
            {
                voiceAge += dt;
                Meow = Math.Max(0f, Meow - (float)dt * 2.1f);
            }

            // Start from the breed's authentic front-facing idle rig (angle = 0 faces +Z toward viewer).
            Pose(now * 0.25, 0, 0, 0, 0);

            double idleSec = bs.TimeSec - bs.LastActionTime;
            bool sleepy = idleSec > 8.0 && !bs.MusicActive && bs.HeldCount == 0;
            bool musicBeat = bs.MusicActive && bs.MusicBeatPulse > 0.42f;
            bool excited = bs.RatePerSec >= 3.8f;

            // Seat face, neck, and plump chest solidly right against the slanted desk edge (zero under-chin arch!).
            float targetHeadY = breed.Kind == AnimalKind.Rabbit ? -23f : -28f;
            float breath = (float)Math.Sin(now * (sleepy ? 1.5 : 2.6)) * (sleepy ? 1.0f : 0.6f);
            float curHeadY = J[4].Z * S - J[4].Y * C;
            float liftY = (curHeadY - (targetHeadY + bs.HeadBob * 0.7f + breath)) / C;

            // Shift ONLY position joints — NEVER corrupt direction basis vectors (J[5..7] head axes, J[12/17/22/27] foot dirs)!
            for (int i = 0; i <= 40; i++)
            {
                if ((i >= 5 && i <= 7) || i == 12 || i == 17 || i == 22 || i == 27) continue;
                J[i].Y += liftY;
            }
            // Keep torso nestled solidly behind the desk edge with zero hollow gap between arms.
            J[0].Y += 0.5f;
            J[1].Y += 0.8f;
            J[2].Y += 1.0f;
            J[3].Y += 1.2f;

            // Anchor S-wave tail root DEEP inside pelvis J[0] so it grows continuously from the body.
            if (breed.Kind != AnimalKind.Hamster && breed.Kind != AnimalKind.Rabbit && breed.Key != "pug")
            {
                float segLen = (breed.Kind == AnimalKind.Cat ? 46f : Math.Min(36f, breed.TailLength)) / 12f;
                float wagFreq = excited ? 8.2f : (bs.MusicActive ? 5.0f : 2.1f);
                float wagAmp = excited ? 0.34f : (bs.MusicActive ? 0.28f : 0.14f);
                Joint root = new Joint(J[0].X + breed.PelvisR * 0.45f, J[0].Y - 2f, J[0].Z - breed.PelvisR * 0.35f);
                J[28] = root;
                for (int i = 1; i <= 12; i++)
                {
                    float u = i / 12f;
                    float sway = (float)Math.Sin(now * wagFreq - u * 2.4f) * wagAmp * u;
                    float dx = (float)Math.Cos(u * 1.15f) + 0.18f;
                    float dy = (float)Math.Sin(u * 2.1f - 0.55f) * 0.72f + sway;
                    float dz = -0.35f;
                    Joint dir = new Joint(dx, dy, dz).Unit;
                    J[28 + i] = J[27 + i] + dir * segLen;
                }
            }
            else if (breed.Key == "pug")
            {
                // Tuck pug's curly tail cleanly behind its back below desk edge.
                for (int i = 28; i <= 40; i++)
                    J[i] = new Joint(J[0].X, J[0].Y - 18f, J[0].Z - breed.PelvisR - (i - 28) * 0.5f);
            }
            else if (breed.Kind == AnimalKind.Rabbit)
            {
                // Keep rabbit puff tail neatly tucked behind rump below desk line.
                J[40] = new Joint(J[0].X, J[0].Y - 18f, J[0].Z - breed.PelvisR);
            }

            // Expressive head aim, tilt, ear bounce, blink and mouth.
            float lookX = (bs.MouseU - 0.5f) * 0.24f + (bs.ActiveKeyIdx >= 0 ? 0.15f : 0f);
            float lookY = (bs.MouseV - 0.5f) * 0.08f + (bs.ActiveKeyIdx >= 0 ? -0.06f : 0f) + 0.08f;
            float musicTilt = bs.MusicActive ? (float)Math.Sin(now * (Math.PI * 118.0 / 60.0)) * 0.08f : 0f;
            float fdt = (float)Math.Min(0.05, Math.Max(0.001, dt));
            double aimGain = 1.0 - Math.Exp(-fdt / 0.065);
            neckYaw += (lookX - neckYaw) * aimGain;
            neckPitch += (lookY - neckPitch) * aimGain;
            neckRoll = 0.092 + musicTilt;
            GazeX = (bs.MouseU - 0.5f) * 0.85f + (bs.ActiveKeyIdx >= 0 ? 0.55f : 0f);
            GazeY = (bs.MouseV - 0.5f) * 0.55f + (bs.ActiveKeyIdx >= 0 ? -0.35f : 0f);

            float earPop = bs.EarBounce * 0.85f;
            J[EarStart] = new Joint(-0.08f + earPop, 0.04f, 0f);
            J[EarStart + 1] = new Joint(-0.08f + earPop, 0.04f, 0f);

            if (sleepy)
            {
                Open = 0.04f;
                Expression = new Joint(0.45f, 0f, 0f);
                pupilDilation = 0.35;
            }
            else if (musicBeat)
            {
                Open = 0.22f;
                Expression = new Joint(0.95f, 0.12f, 0f);
                pupilDilation = 0.72;
            }
            else if (excited)
            {
                Open = 1f;
                Expression = new Joint(0.85f, 0.65f, 0f);
                pupilDilation = 0.88;
            }
            else
            {
                Open = Math.Max(0.06f, 1f - bs.BlinkAmt);
                Expression = new Joint(bs.RatePerSec > 1.0f ? 0.35f : 0.15f, 0f, 0f);
                pupilDilation = bs.RatePerSec > 1.0f ? 0.70 : 0.52;
            }

            // Pick viewer-LEFT (mouse) and viewer-RIGHT (keyboard) front legs dynamically.
            int kbLeg = J[8].X >= J[13].X ? 8 : 13;
            int mouseLeg = kbLeg == 8 ? 13 : 8;

            // Mouse Arm (viewer-LEFT) anchored directly to the real 3D chest J[2], smoothly draping onto mouse.
            bool clickDown = bs.LmbDown || bs.TimeSec < bs.LmbDwell || bs.RmbDown || bs.TimeSec < bs.RmbDwell;
            SKPoint mp = BongoState.LerpQuad(BongoState.Mousepad, bs.MouseU, bs.MouseV);
            Joint mShoulder = new Joint(J[2].X - breed.ChestR * 0.76f, J[2].Y - 1.5f, J[2].Z + 3.0f);
            Joint mWrist = BongoScreenTo3D(mp.X + 2.8f, mp.Y + 0.6f + (clickDown ? 0.9f : 0f), 14f);
            Joint mElbow = Joint.Mix(mShoulder, mWrist, 0.44f) + new Joint(-2.2f, 4.2f, 3.0f);
            Joint mDir = new Joint(mWrist.X - mShoulder.X, 0f, mWrist.Z - mShoulder.Z).Unit;
            if (mDir.Length < 0.1f) mDir = new Joint(-0.6f, 0f, 0.8f).Unit;
            J[mouseLeg] = mShoulder;
            J[mouseLeg + 1] = mElbow;
            J[mouseLeg + 2] = mWrist;
            J[mouseLeg + 3] = mWrist + mDir * 2.0f;
            J[mouseLeg + 4] = mDir;

            // Keyboard Slapping Arm (viewer-RIGHT) anchored directly to real 3D chest J[2], snapping onto keycap!
            float hoverX = BongoState.PawHoverX + (float)Math.Sin(now * 2.2) * 1.4f;
            float hoverY = BongoState.PawHoverY + (float)Math.Sin(now * 3.1) * 0.9f - (bs.MusicActive ? bs.MusicBeatPulse * 5.2f : 0f);
            float curX = hoverX + (bs.PawCurX - hoverX) * bs.PawDownAmt;
            float curY = hoverY + (bs.PawCurY - hoverY) * bs.PawDownAmt;
            float curH = 26f + (13f - 26f) * bs.PawDownAmt;

            Joint kShoulder = new Joint(J[2].X + breed.ChestR * 0.76f, J[2].Y - 1.5f, J[2].Z + 3.0f);
            Joint kWrist = BongoScreenTo3D(curX, curY, curH);
            Joint kElbow = Joint.Mix(kShoulder, kWrist, 0.44f) + new Joint(2.2f, 4.8f + (1f - bs.PawDownAmt) * 4.8f, 2.8f);
            Joint kDir = new Joint(kWrist.X - kShoulder.X, 0f, kWrist.Z - kShoulder.Z).Unit;
            if (kDir.Length < 0.1f) kDir = new Joint(0.6f, 0f, 0.8f).Unit;
            J[kbLeg] = kShoulder;
            J[kbLeg + 1] = kElbow;
            J[kbLeg + 2] = kWrist;
            J[kbLeg + 3] = kWrist + kDir * 2.0f;
            J[kbLeg + 4] = kDir;
        }
    }
}
