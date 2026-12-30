using System;
using SkiaSharp;

namespace CatCursorLite
{
    sealed partial class Motion
    {
        BreedSpec breed = BreedSpec.All[0];

        public BreedSpec Breed { get { return breed; } }
        public string BreedKey { get { return breed.Key; } }

        public void SetBreed(string key)
        {
            breed = BreedSpec.Find(key);
            ConfigurePersonality(breed.DefaultPersonality, moodMode);
        }
    }

    sealed partial class Renderer
    {
        static readonly uint ColCream = PackBgra(new SKColor(0xFF, 0xF7, 0xE9));
        static readonly uint ColInk = PackBgra(new SKColor(0x24, 0x22, 0x31));
        static readonly uint ColOrange = PackBgra(new SKColor(0xE9, 0x8A, 0x38));
        static readonly uint ColSeal = PackBgra(new SKColor(0x53, 0x3B, 0x39));
        static readonly uint ColRagGrey = PackBgra(new SKColor(0x84, 0x77, 0x72));

        static readonly SKImageRasterReleaseDelegate NoRelease = delegate { };
        readonly float[] coatScore = new float[W * H];
        readonly float[] coatDepth = new float[W * H];
        readonly byte[] coatOwner = new byte[W * H];
        readonly Joint[] legHip = new Joint[4];
        readonly Joint[] legVec = new Joint[4];
        readonly float[] legLen2 = new float[4];
        readonly Joint[] tailSegBase = new Joint[12];
        readonly Joint[] tailSegDir = new Joint[12];
        readonly float[] tailSegInvLen2 = new float[12];
        SKBitmap coatTile;
        SKPixmap coatPixmap;
        SKImage coatImage;
        int minCol, maxCol, minRow, maxRow;
        int dirtyC0, dirtyC1 = W - 1, dirtyR0, dirtyR1 = H - 1;
        bool coatDirtyInit;
        BreedSpec breed = BreedSpec.All[0];

        static uint PackBgra(SKColor c)
        {
            return ((uint)c.Alpha << 24) | ((uint)c.Red << 16) | ((uint)c.Green << 8) | c.Blue;
        }

        static float Dot3(Joint a, Joint b)
        {
            return a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        }

        void ResetCoatTile()
        {
            if (breed.Pattern == CoatPattern.Solid) return;
            if (!coatDirtyInit) {
                for (int i = 0; i < coatScore.Length; i++) {
                    coatScore[i] = -1e9f;
                    coatOwner[i] = 255;
                }
                coatDirtyInit = true;
            } else if (dirtyC1 >= dirtyC0 && dirtyR1 >= dirtyR0) {
                for (int row = dirtyR0; row <= dirtyR1; row++) {
                    int idx = row * W + dirtyC0;
                    for (int col = dirtyC0; col <= dirtyC1; col++, idx++) {
                        coatScore[idx] = -1e9f;
                        coatOwner[idx] = 255;
                    }
                }
            }
            minCol = W; maxCol = -1;
            minRow = H; maxRow = -1;
        }

        void RecordCoatPixel(int idx, int col, int row, byte part, float z, float height, float q)
        {
            float rank, d;
            if (q <= 1f) {
                d = z + height * (float)Math.Sqrt(Math.Max(0f, 1f - q));
                rank = d;
            } else {
                d = z;
                rank = -1000f - (q - 1f) * 1000f + z * 0.08f;
            }
            if (rank > coatScore[idx]) {
                coatScore[idx] = rank;
                coatDepth[idx] = d;
                coatOwner[idx] = part;
                if (col < minCol) minCol = col;
                if (col > maxCol) maxCol = col;
                if (row < minRow) minRow = row;
                if (row > maxRow) maxRow = row;
            }
        }

        unsafe void PaintCoatPattern(SKCanvas g)
        {
            if (maxCol < minCol || maxRow < minRow) return;
            int c0 = Math.Max(0, minCol), c1 = Math.Min(W - 1, maxCol);
            int r0 = Math.Max(0, minRow), r1 = Math.Min(H - 1, maxRow);
            dirtyC0 = c0; dirtyC1 = c1; dirtyR0 = r0; dirtyR1 = r1;

            if (coatTile == null) {
                coatTile = new SKBitmap(W, H, SKColorType.Bgra8888, SKAlphaType.Premul);
                coatPixmap = coatTile.PeekPixels();
                coatImage = SKImage.FromPixels(coatPixmap, NoRelease);
            }

            uint baseCol = PackBgra(breed.Fur);
            uint stripeCol = PackBgra(breed.Stripe);
            uint accentCol = breed.Pattern == CoatPattern.Siamese ? ColSeal
                           : breed.Pattern == CoatPattern.Ragdoll ? ColRagGrey : ColInk;

            // Exact inverse 3x3 head basis (handles squash/blending identically to web/breeds.js).
            Joint ax = Joint.Cross(j[6], j[7]);
            Joint ay = Joint.Cross(j[7], j[5]);
            Joint az = Joint.Cross(j[5], j[6]);
            float det = Dot3(j[5], ax);
            if (Math.Abs(det) > 1e-5f) {
                float inv = 1f / det;
                ax = ax * inv; ay = ay * inv; az = az * inv;
            }

            // Spine basis for torso markings & tabby saddles.
            Joint pelvis = j[0], chest = j[2];
            Joint along = chest - pelvis;
            float length2 = Math.Max(1f, Dot3(along, along));
            Joint hipSpan = j[8] - j[13];
            Joint side = (hipSpan - along * (Dot3(hipSpan, along) / length2)).Unit;
            Joint back = Joint.Cross(along, side).Unit;

            bool siam = breed.Pattern == CoatPattern.Siamese;
            bool rag = breed.Pattern == CoatPattern.Ragdoll;
            bool calico = breed.Pattern == CoatPattern.Calico;
            bool tux = breed.Pattern == CoatPattern.Tuxedo;
            bool tabby = breed.Pattern == CoatPattern.Tabby;

            // Precompute leg and tail segment axes once per frame (zero GC, ~4x faster tabby tail loop).
            if (tabby) {
                for (int n = 0; n < 4; n++) {
                    int k = 8 + n * 5;
                    legHip[n] = Joint.Mix(j[k], n < 2 ? j[2] : j[0], .22f);
                    legVec[n] = j[k + 2] - legHip[n];
                    legLen2[n] = Math.Max(1f, Dot3(legVec[n], legVec[n]));
                }
                for (int seg = 0; seg < 12; seg++) {
                    Joint a0 = j[28 + seg], ab = j[29 + seg] - a0;
                    tailSegBase[seg] = a0;
                    tailSegDir[seg] = ab;
                    tailSegInvLen2[seg] = 1f / Math.Max(.01f, Dot3(ab, ab));
                }
            }

            uint* dst = (uint*)coatTile.GetPixels();
            float invSx = 1f / breed.SkullX, invSy = 1f / breed.SkullY, invSz = 1f / breed.SkullZ;

            for (int row = r0; row <= r1; row++) {
                float py = row - Oy;
                int rowIdx = row * W;
                for (int col = c0; col <= c1; col++) {
                    int idx = rowIdx + col;
                    byte id = coatOwner[idx];
                    if (id == 255) { dst[idx] = baseCol; continue; }

                    uint pixel = baseCol;
                    float x = col - Ox;
                    float d = coatDepth[idx];
                    float y = d * S - py * C;
                    float z = d * C + py * S;

                    if (tabby) {
                        if (id == 6) {
                            float dx = x - j[4].X, dy = y - j[4].Y, dz = z - j[4].Z;
                            float hx = (dx * ax.X + dy * ax.Y + dz * ax.Z) * invSx;
                            float hy = (dx * ay.X + dy * ay.Y + dz * ay.Z) * invSy;
                            float hz = (dx * az.X + dy * az.Y + dz * az.Z) * invSz;
                            float rLen = (float)Math.Sqrt(hx * hx + hy * hy + hz * hz);
                            if (rLen > 1e-3f) {
                                float ux = hx / rLen, uy = hy / rLen, uz = hz / rLen;
                                float azA = (float)Math.Asin(Clamp(ux, -1f, 1f));
                                float absAz = Math.Abs(azA);
                                float elA = (float)Math.Atan2(uy, uz);
                                // 3 forehead stripes, 3 crown/nape stripes, and 2 cheek stripes per side.
                                bool hit =
                                    (elA >= .60f && elA <= 1.58f && (absAz < .082f || Math.Abs(absAz - .285f) < .068f)) ||
                                    (elA >= 1.76f && elA <= 2.94f && (absAz < .082f || Math.Abs(absAz - .39f) < .072f));
                                if (!hit && absAz >= .90f && absAz <= 1.48f) {
                                    float f = (absAz - .92f) / .54f;
                                    float c1El = .02f - .27f * f;
                                    float c2El = -.42f - .50f * f;
                                    hit = Math.Abs(elA - c1El) < .082f || Math.Abs(elA - c2El) < .082f;
                                }
                                if (hit) pixel = stripeCol;
                            }
                        } else if (id == 0) {
                            float dx = x - pelvis.X, dy = y - pelvis.Y, dz = z - pelvis.Z;
                            float u = (dx * along.X + dy * along.Y + dz * along.Z) / length2;
                            float b = dx * back.X + dy * back.Y + dz * back.Z;
                            if (b > -4.5f && u > -.12f && u < 1.10f) {
                                float wBand = .066f * Clamp((b + 5.5f) / 10f, .25f, 1f);
                                if (Math.Abs(u) < wBand || Math.Abs(u - .24f) < wBand ||
                                    Math.Abs(u - .49f) < wBand || Math.Abs(u - .74f) < wBand ||
                                    Math.Abs(u - .98f) < wBand)
                                    pixel = stripeCol;
                            }
                        } else if (id >= 1 && id <= 4) {
                            int n = id - 1;
                            float dx = x - legHip[n].X, dy = y - legHip[n].Y, dz = z - legHip[n].Z;
                            float lt = (dx * legVec[n].X + dy * legVec[n].Y + dz * legVec[n].Z) / legLen2[n];
                            if (Math.Abs(lt - .56f) < .068f || Math.Abs(lt - .84f) < .068f)
                                pixel = stripeCol;
                        } else if (id == 5) {
                            // Nearest point along precomputed tail segments 0..11 for rings + solid tip.
                            float bestD2 = 1e9f, bestS = 0;
                            for (int seg = 0; seg < 12; seg++) {
                                Joint a0 = tailSegBase[seg], ab = tailSegDir[seg];
                                float rx = x - a0.X, ry = y - a0.Y, rz = z - a0.Z;
                                float t = (rx * ab.X + ry * ab.Y + rz * ab.Z) * tailSegInvLen2[seg];
                                if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
                                float px = ab.X * t - rx, py2 = ab.Y * t - ry, pz = ab.Z * t - rz;
                                float d2 = px * px + py2 * py2 + pz * pz;
                                if (d2 < bestD2) { bestD2 = d2; bestS = seg + t; }
                            }
                            if (bestS > 10.6f || Math.Abs(bestS - 2.5f) < .42f || Math.Abs(bestS - 4.7f) < .42f ||
                                Math.Abs(bestS - 6.9f) < .42f || Math.Abs(bestS - 9.1f) < .42f)
                                pixel = stripeCol;
                        }
                    } else if (id == 6) {
                        float dx = x - j[4].X, dy = y - j[4].Y, dz = z - j[4].Z;
                        float hx = dx * ax.X + dy * ax.Y + dz * ax.Z;
                        float hy = dx * ay.X + dy * ay.Y + dz * ay.Z;
                        float hz = dx * az.X + dy * az.Y + dz * az.Z;
                        float absX = Math.Abs(hx);
                        if (siam) {
                            if (hz > 0 && Sq(hx / 22f) + Sq((hy + 1f) / 17f) < 1f) pixel = ColSeal;
                        } else if (rag || tux) {
                            float blaze = (rag ? 14f : 7f) - absX * 1.95f;
                            bool bib = hy < blaze || Sq(hx / 12f) + Sq((hy + 13f) / 10f) < 1f;
                            pixel = (hz > 5f && bib) ? ColCream : accentCol;
                        } else if (calico) {
                            float line = 17f - 1.05f * absX - 4f * (float)Math.Sin(absX * .16f) + .09f * hz;
                            if (hy > line && absX > 1f) pixel = hx < 0 ? ColInk : ColOrange;
                        }
                    } else if (id == 7 || id == 8) {
                        pixel = (calico && id == 7) ? ColOrange : accentCol;
                    } else if (id == 5) {
                        pixel = accentCol;
                    } else if (id == 0) {
                        float dx = x - pelvis.X, dy = y - pelvis.Y, dz = z - pelvis.Z;
                        float u = (dx * along.X + dy * along.Y + dz * along.Z) / length2;
                        float b = dx * back.X + dy * back.Y + dz * back.Z;
                        float a = dx * side.X + dy * side.Y + dz * side.Z;
                        if (calico) {
                            if (b > -11f && Sq((u - .07f) / .46f) + Sq((Math.Abs(a) - 12f) / 11f) < 1f)
                                pixel = a > 0 ? ColInk : ColOrange;
                            if (b > -9f && Sq((u - .98f) / .44f) + Sq((Math.Abs(a) - 16f) / 11f) < 1f)
                                pixel = a > 0 ? ColOrange : ColInk;
                        } else if ((tux || rag) && u > .48f && b < 14f * Math.Max(0f, u - .85f) && Math.Abs(a) < 5f + 6f * Math.Min(u, 1.4f)) {
                            pixel = ColCream;
                        }
                    } else if (id >= 1 && id <= 4) {
                        int n = id - 1;
                        Joint foot = j[8 + n * 5 + 3];
                        float dist2 = Sq(x - foot.X) + Sq(y - foot.Y) + Sq(z - foot.Z);
                        if ((siam || tux || rag) && dist2 < (siam ? 98f : 65f))
                            pixel = siam ? ColSeal : ColCream;
                        if (calico && dist2 > 210f && n >= 2)
                            pixel = n == 2 ? ColInk : ColOrange;
                    }

                    dst[idx] = pixel;
                }
            }

            g.Save();
            g.ClipPath(skin, SKClipOperation.Intersect, true);
            var srcRect = new SKRect(c0, r0, c1 + 1, r1 + 1);
            var dstRect = new SKRect(c0 - Ox, r0 - Oy, c1 + 1 - Ox, r1 + 1 - Oy);
            g.DrawImage(coatImage, srcRect, dstRect, new SKSamplingOptions(SKFilterMode.Linear));
            g.Restore();
        }

        void DisposeBreedResources()
        {
            if (coatImage != null) { coatImage.Dispose(); coatImage = null; }
            if (coatPixmap != null) { coatPixmap.Dispose(); coatPixmap = null; }
            if (coatTile != null) { coatTile.Dispose(); coatTile = null; }
        }
    }
}
