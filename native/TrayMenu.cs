using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace CatCursorLite
{
    // Modern Windows 10/11-aware tray menu renderer (auto-follows system Light/Dark
    // taskbar theme) plus crisp supersampled miniature cat-head icons for all 8 breeds.
    sealed class TrayMenuRenderer : ToolStripProfessionalRenderer
    {
        public bool Dark { get; private set; }

        Color bg, border, sep, headerBg, headerBorder, hoverFill, hoverBorder;
        Color text, mutedText, accent, checkBg, statusLive, statusPaused;

        public TrayMenuRenderer() : base(new EmptyColorTable())
        {
            RoundedEdges = false;
            RefreshTheme();
        }

        public static bool SystemUsesDarkTaskbar()
        {
            try {
                using (var key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false)) {
                    if (key != null) {
                        object v = key.GetValue("SystemUsesLightTheme");
                        if (v is int) return ((int)v) == 0;
                    }
                }
            } catch { }
            return false;
        }

        public void RefreshTheme()
        {
            ApplyTheme(SystemUsesDarkTaskbar());
        }

        public void ApplyTheme(bool dark)
        {
            Dark = dark;
            if (dark) {
                bg = Color.FromArgb(35, 34, 41);
                border = Color.FromArgb(66, 64, 78);
                sep = Color.FromArgb(56, 54, 66);
                headerBg = Color.FromArgb(46, 44, 54);
                headerBorder = Color.FromArgb(64, 62, 76);
                hoverFill = Color.FromArgb(55, 53, 66);
                hoverBorder = Color.FromArgb(80, 77, 94);
                text = Color.FromArgb(244, 241, 236);
                mutedText = Color.FromArgb(164, 160, 174);
                accent = Color.FromArgb(255, 198, 72);
                checkBg = Color.FromArgb(60, 255, 198, 72);
                statusLive = Color.FromArgb(78, 200, 126);
                statusPaused = Color.FromArgb(240, 172, 66);
            } else {
                bg = Color.FromArgb(252, 251, 248);
                border = Color.FromArgb(220, 213, 202);
                sep = Color.FromArgb(234, 228, 218);
                headerBg = Color.FromArgb(245, 240, 231);
                headerBorder = Color.FromArgb(230, 222, 208);
                hoverFill = Color.FromArgb(241, 235, 224);
                hoverBorder = Color.FromArgb(224, 215, 199);
                text = Color.FromArgb(34, 31, 38);
                mutedText = Color.FromArgb(124, 118, 111);
                accent = Color.FromArgb(218, 146, 18);
                checkBg = Color.FromArgb(44, 232, 168, 36);
                statusLive = Color.FromArgb(46, 162, 92);
                statusPaused = Color.FromArgb(214, 140, 28);
            }
        }

        public Color BackgroundColor { get { return bg; } }
        public Color TextColor { get { return text; } }
        public Color MutedColor { get { return mutedText; } }
        public Color AccentColor { get { return accent; } }

        static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            var p = new GraphicsPath();
            int d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (var b = new SolidBrush(bg))
                e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            // Keep uniform seamless background across the entire menu (no legacy grey gutter strip).
            using (var b = new SolidBrush(bg))
                e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            var r = new Rectangle(0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
            using (var p = new Pen(border, 1f))
                e.Graphics.DrawRectangle(p, r);
        }

        static void ItemHorizontalSpan(ToolStripItem item, ToolStrip strip, out int leftEdge, out int rightEdge)
        {
            leftEdge = -item.Bounds.Left;
            int hostW = strip != null ? strip.ClientRectangle.Width : (item.Bounds.Left + item.Bounds.Width);
            rightEdge = Math.Min(item.Bounds.Width, hostW - item.Bounds.Left);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int leftEdge, rightEdge;
            ItemHorizontalSpan(e.Item, e.ToolStrip, out leftEdge, out rightEdge);
            int y = e.Item.ContentRectangle.Top + e.Item.ContentRectangle.Height / 2;
            using (var p = new Pen(sep, 1f))
                e.Graphics.DrawLine(p, leftEdge + 12, y, rightEdge - 12, y);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            int leftEdge, rightEdge;
            ItemHorizontalSpan(e.Item, e.ToolStrip, out leftEdge, out rightEdge);
            int spanW = Math.Max(20, (rightEdge - leftEdge) - 12);
            if ("header".Equals(e.Item.Tag)) {
                var hr = new Rectangle(leftEdge + 6, 2, spanW, e.Item.Bounds.Height - 4);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = RoundRect(hr, 7))
                using (var fill = new SolidBrush(headerBg))
                using (var pen = new Pen(headerBorder, 1f)) {
                    e.Graphics.FillPath(fill, path);
                    e.Graphics.DrawPath(pen, path);
                }
                return;
            }
            if (!e.Item.Enabled) return;
            if (!e.Item.Selected && !e.Item.Pressed) return;
            var r = new Rectangle(leftEdge + 6, 1, spanW, e.Item.Bounds.Height - 2);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = RoundRect(r, 6))
            using (var fill = new SolidBrush(hoverFill))
            using (var pen = new Pen(hoverBorder, 1f)) {
                e.Graphics.FillPath(fill, path);
                e.Graphics.DrawPath(pen, path);
            }
        }

        protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e)
        {
            if (e.Image == null) return;
            // Render header and enabled breed icons crisp in full color (prevent WinForms greyscale
            // dimming on the disabled status header card).
            if ("header".Equals(e.Item.Tag) || e.Item.Enabled) {
                int w = Math.Min(e.Image.Width, e.ImageRectangle.Width);
                int h = Math.Min(e.Image.Height, e.ImageRectangle.Height);
                int x = e.ImageRectangle.Left + (e.ImageRectangle.Width - w) / 2;
                int y = e.ImageRectangle.Top + (e.ImageRectangle.Height - h) / 2;
                if ("header".Equals(e.Item.Tag)) {
                    int leftEdge, rightEdge;
                    ItemHorizontalSpan(e.Item, e.ToolStrip, out leftEdge, out rightEdge);
                    // Keep comfortable 7px inner left padding inside the rounded header card.
                    x = Math.Max(x, leftEdge + 13);
                    y = (e.Item.Bounds.Height - h) / 2;
                }
                e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                e.Graphics.DrawImage(e.Image, new Rectangle(x, y, w, h));
                return;
            }
            base.OnRenderItemImage(e);
        }

        void DrawCheckMark(Graphics g, float cx, float cy)
        {
            using (var pen = new Pen(accent, 1.9f) {
                StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round
            }) {
                g.DrawLines(pen, new PointF[] {
                    new PointF(cx - 4.0f, cy + 0.3f),
                    new PointF(cx - 1.1f, cy + 3.1f),
                    new PointF(cx + 4.3f, cy - 2.9f)
                });
            }
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var mi = e.Item as ToolStripMenuItem;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            if (mi != null && mi.Image != null) {
                int leftEdge, rightEdge;
                ItemHorizontalSpan(e.Item, e.ToolStrip, out leftEdge, out rightEdge);
                // Breed item with avatar icon: frame the icon with a soft gold pill + draw a crisp check on the right.
                Rectangle frame = new Rectangle(e.ImageRectangle.Left - 1, e.ImageRectangle.Top - 1,
                    e.ImageRectangle.Width + 2, e.ImageRectangle.Height + 2);
                using (var pill = RoundRect(frame, 6))
                using (var fill = new SolidBrush(checkBg))
                using (var pen = new Pen(accent, 1.35f)) {
                    e.Graphics.FillPath(fill, pill);
                    e.Graphics.DrawPath(pen, pill);
                }
                DrawCheckMark(e.Graphics, rightEdge - 18f, e.Item.Bounds.Height * 0.5f);
                return;
            }

            // Standard checkbox/radio item: compact 16x16 centered gold pill + crisp checkmark.
            int cx = e.ImageRectangle.Left + e.ImageRectangle.Width / 2;
            int cy = e.ImageRectangle.Top + e.ImageRectangle.Height / 2;
            Rectangle box = new Rectangle(cx - 8, cy - 8, 16, 16);
            using (var pill = RoundRect(box, 5))
            using (var fill = new SolidBrush(checkBg))
                e.Graphics.FillPath(fill, pill);
            DrawCheckMark(e.Graphics, cx, cy);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            int leftEdge, rightEdge;
            ItemHorizontalSpan(e.Item, e.Item != null ? e.Item.Owner : null, out leftEdge, out rightEdge);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float cx = rightEdge - 15f;
            float cy = e.Item.Bounds.Height * 0.5f;
            using (var pen = new Pen(e.Item.Enabled ? mutedText : sep, 1.5f) {
                StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round
            }) {
                e.Graphics.DrawLines(pen, new PointF[] {
                    new PointF(cx - 2.0f, cy - 3.6f),
                    new PointF(cx + 2.0f, cy),
                    new PointF(cx - 2.0f, cy + 3.6f)
                });
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            int leftEdge, rightEdge;
            ItemHorizontalSpan(e.Item, e.ToolStrip, out leftEdge, out rightEdge);
            bool isHeader = "header".Equals(e.Item.Tag);
            Color primaryColor = isHeader ? text : (e.Item.Enabled ? text : mutedText);
            int sepIdx = e.Text != null ? e.Text.IndexOf("  ·  ", StringComparison.Ordinal) : -1;
            if (sepIdx > 0) {
                string mainPart = e.Text.Substring(0, sepIdx);
                string subPart = e.Text.Substring(sepIdx + 5);
                var mi = e.Item as ToolStripMenuItem;
                bool hasDrop = mi != null && mi.HasDropDownItems;
                bool hasRightCheck = mi != null && mi.Image != null && !isHeader && !hasDrop;
                int rightMargin = isHeader ? 15 : (hasDrop || hasRightCheck ? 28 : 14);
                int textLeft = isHeader ? Math.Max(e.TextRectangle.Left, leftEdge + 38) : e.TextRectangle.Left;
                int textTop = 0, textH = e.Item.Bounds.Height;

                TextRenderer.DrawText(e.Graphics, mainPart, e.TextFont,
                    new Rectangle(textLeft, textTop, Math.Max(20, (rightEdge - rightMargin) - textLeft), textH),
                    primaryColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

                Size mainSize = TextRenderer.MeasureText(e.Graphics, mainPart, e.TextFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                int subLeft = textLeft + mainSize.Width + 10;
                int subWidth = Math.Max(12, (rightEdge - rightMargin) - subLeft);
                Rectangle subRect = new Rectangle(subLeft, textTop, subWidth, textH);

                if (isHeader) {
                    using (var subFont = new Font(e.TextFont.FontFamily, Math.Max(8f, e.TextFont.Size - 0.5f), FontStyle.Regular)) {
                        Size subSize = TextRenderer.MeasureText(e.Graphics, subPart, subFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                        TextRenderer.DrawText(e.Graphics, subPart, subFont, subRect, mutedText,
                            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                        // Status dot with crisp 4px gap before "陪伴中" / "已暂停"
                        float dotX = (rightEdge - rightMargin) - subSize.Width - 13.5f;
                        if (dotX > subLeft) {
                            Color dotCol = subPart.IndexOf("暂停", StringComparison.Ordinal) >= 0 ? statusPaused : statusLive;
                            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                            using (var db = new SolidBrush(dotCol))
                                e.Graphics.FillEllipse(db, dotX, textH * 0.5f - 3.0f, 6.0f, 6.0f);
                        }
                    }
                    return;
                }

                TextRenderer.DrawText(e.Graphics, subPart, e.TextFont, subRect, mutedText,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                return;
            }

            e.TextColor = primaryColor;
            TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont,
                new Rectangle(e.TextRectangle.Left, 0, Math.Max(20, (rightEdge - 14) - e.TextRectangle.Left), e.Item.Bounds.Height),
                primaryColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }

        sealed class EmptyColorTable : ProfessionalColorTable
        {
            public override Color MenuStripGradientBegin { get { return Color.Transparent; } }
            public override Color MenuStripGradientEnd { get { return Color.Transparent; } }
        }
    }

    // Crisp supersampled miniature breed cat-head icons for the tray menu.
    sealed class BreedIconBank : IDisposable
    {
        readonly Dictionary<string, Bitmap> icons = new Dictionary<string, Bitmap>();

        public Bitmap Get(string coat, int side = 18)
        {
            string key = (coat ?? "black") + ":" + side;
            Bitmap bmp;
            if (!icons.TryGetValue(key, out bmp)) {
                bmp = DrawCatHead(coat ?? "black", side);
                icons[key] = bmp;
            }
            return bmp;
        }

        static Color Hex(int r, int g, int b) { return Color.FromArgb(255, r, g, b); }

        internal static Bitmap DrawCatHead(string coat, int side)
        {
            using (var hi = new Bitmap(side * 4, side * 4, PixelFormat.Format32bppPArgb)) {
                using (var g = Graphics.FromImage(hi)) {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    g.ScaleTransform(side / 4f, side / 4f);
                    g.TranslateTransform(8f, 8.6f);

                    Color fill = Hex(0x14, 0x13, 0x18), outline = Hex(0x14, 0x13, 0x18);
                    Color eye = Hex(0xFF, 0xBD, 0x39), pupil = Hex(0x18, 0x15, 0x21);
                    bool hasPupil = false;

                    if (coat == "orange") { fill = Hex(0xEE, 0x8E, 0x35); outline = Hex(0x9C, 0x45, 0x0C); eye = Hex(0xFF, 0xF3, 0xD6); pupil = Hex(0x1D, 0x0D, 0x04); hasPupil = true; }
                    else if (coat == "british") { fill = Hex(0x78, 0x89, 0x9F); outline = Hex(0x36, 0x42, 0x58); eye = Hex(0xFF, 0xC2, 0x51); hasPupil = true; }
                    else if (coat == "siamese") { fill = Hex(0xEF, 0xD5, 0xB0); outline = Hex(0x53, 0x3B, 0x39); eye = Hex(0x79, 0xDE, 0xFF); hasPupil = true; }
                    else if (coat == "ragdoll") { fill = Hex(0xF7, 0xEF, 0xE5); outline = Hex(0x6E, 0x61, 0x5C); eye = Hex(0x79, 0xDB, 0xFF); hasPupil = true; }
                    else if (coat == "silver") { fill = Hex(0xC6, 0xCD, 0xD3); outline = Hex(0x3E, 0x45, 0x52); eye = Hex(0x99, 0xCC, 0x66); hasPupil = true; }
                    else if (coat == "calico") { fill = Hex(0xFF, 0xF7, 0xE9); outline = Hex(0x5E, 0x46, 0x3B); eye = Hex(0x8E, 0xC6, 0x6E); hasPupil = true; }
                    else if (coat == "tuxedo") { fill = Hex(0x24, 0x22, 0x31); outline = Hex(0x14, 0x12, 0x1C); eye = Hex(0xFF, 0xD6, 0x67); hasPupil = true; }

                    using (var path = new GraphicsPath()) {
                        BreedSpec pet=BreedSpec.Find(coat);
                        if(pet.Kind!=AnimalKind.Cat) {
                            fill=Color.FromArgb(pet.Fur.Red,pet.Fur.Green,pet.Fur.Blue);
                            hasPupil=true;
                            eye=Color.White;
                            path.FillMode=FillMode.Winding;
                            path.AddEllipse(-6,-4,12,10);
                            for(int s=-1;s<=1;s+=2) {
                                if(pet.Kind==AnimalKind.Dog) path.AddEllipse(s*5-2,-4,4,7);
                                else path.AddEllipse(s*3-2,-7,4,pet.Kind==AnimalKind.Rabbit?8:5);
                            }
                        } else {
                        float cheek = coat == "british" ? 7.2f : 6.8f;
                        path.AddBezier(-5.8f, -1f, -5.8f, -3f, -5.8f, -6.9f, -4.8f, -6.9f);
                        path.AddBezier(-4.8f, -6.9f, -3.8f, -6.9f, -2f, -4.8f, -1.5f, -4.4f);
                        path.AddLine(-1.5f, -4.4f, 1.5f, -4.4f);
                        path.AddBezier(1.5f, -4.4f, 2f, -4.8f, 3.8f, -6.9f, 4.8f, -6.9f);
                        path.AddBezier(4.8f, -6.9f, 5.8f, -6.9f, 5.8f, -3f, 5.8f, -1f);
                        path.AddBezier(5.8f, -1f, cheek, 3f, 4f, 5.4f, 0f, 5.4f);
                        path.AddBezier(0f, 5.4f, -4f, 5.4f, -cheek, 3f, -5.8f, -1f);
                        path.CloseFigure();
                        }

                        using (var halo = new Pen(Color.FromArgb(225, 255, 255, 255), 1.3f) { LineJoin = LineJoin.Round })
                        using (var br = new SolidBrush(fill)) {
                            g.DrawPath(halo, path);
                            g.FillPath(br, path);
                        }

                        var clip = g.Save();
                        g.SetClip(path, CombineMode.Intersect);
                        if (coat == "orange" || coat == "silver") {
                            using (var st = new Pen(coat == "orange" ? Hex(0xC5, 0x5F, 0x14) : Hex(0x51, 0x58, 0x65), 0.95f) {
                                StartCap = LineCap.Round, EndCap = LineCap.Round
                            }) {
                                g.DrawLine(st, 0f, -4.5f, 0f, -2.0f);
                                g.DrawLine(st, -2.0f, -4.3f, -1.6f, -2.1f);
                                g.DrawLine(st, 2.0f, -4.3f, 1.6f, -2.1f);
                            }
                        } else if (coat == "siamese") {
                            using (var seal = new SolidBrush(Hex(0x53, 0x3B, 0x39))) {
                                g.FillRectangle(seal, -7f, -8f, 5.2f, 4.4f);
                                g.FillRectangle(seal, 1.8f, -8f, 5.2f, 4.4f);
                                g.FillEllipse(seal, -4.8f, -2.9f, 9.6f, 7.4f);
                            }
                        } else if (coat == "ragdoll") {
                            using (var hood = new SolidBrush(Hex(0x84, 0x77, 0x72)))
                            using (var blaze = new SolidBrush(fill)) {
                                g.FillRectangle(hood, -7.5f, -8f, 15f, 8.0f);
                                g.FillPolygon(blaze, new PointF[] {
                                    new PointF(0f, -2.2f), new PointF(-5.4f, 5.8f), new PointF(5.4f, 5.8f)
                                });
                            }
                        } else if (coat == "calico") {
                            using (var dark = new SolidBrush(Hex(0x24, 0x22, 0x31)))
                            using (var org = new SolidBrush(Hex(0xE9, 0x8A, 0x38))) {
                                g.FillPolygon(dark, new PointF[] {
                                    new PointF(-7.5f, -8f), new PointF(0.2f, -8f),
                                    new PointF(-0.4f, -1.2f), new PointF(-7.5f, 0.8f)
                                });
                                g.FillPolygon(org, new PointF[] {
                                    new PointF(0.2f, -8f), new PointF(7.5f, -8f),
                                    new PointF(7.5f, 1.2f), new PointF(0.4f, -1.3f)
                                });
                            }
                        } else if (coat == "tuxedo") {
                            using (var white = new SolidBrush(Hex(0xFF, 0xF7, 0xE9))) {
                                g.FillPolygon(white, new PointF[] {
                                    new PointF(0f, -0.2f), new PointF(-3.7f, 5.8f), new PointF(3.7f, 5.8f)
                                });
                            }
                        }
                        g.Restore(clip);

                        using (var edge = new Pen(outline, 0.95f) { LineJoin = LineJoin.Round })
                            g.DrawPath(edge, path);

                        using (var eb = new SolidBrush(eye))
                        using (var pb = new SolidBrush(pupil)) {
                            for (int d = -1; d <= 1; d += 2) {
                                float x = 2.35f * d;
                                if (!hasPupil) {
                                    g.FillEllipse(eb, x - 1.05f, -1.45f, 2.10f, 2.90f);
                                } else {
                                    g.FillEllipse(eb, x - 1.38f, -1.75f, 2.76f, 3.50f);
                                    g.FillEllipse(pb, x - 0.80f, -1.10f, 1.60f, 2.20f);
                                }
                            }
                        }
                    }
                }
                var result = new Bitmap(side, side, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(result)) {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(hi, new Rectangle(0, 0, side, side), 0, 0, hi.Width, hi.Height, GraphicsUnit.Pixel);
                }
                return result;
            }
        }

        static Bitmap CaptureDropDown(ToolStripDropDown dd, TrayMenuRenderer renderer)
        {
            dd.Renderer = renderer;
            dd.CreateControl();
            dd.PerformLayout();
            Size sz = dd.GetPreferredSize(Size.Empty);
            int w = Math.Max(140, sz.Width);
            int h = Math.Max(80, sz.Height);
            dd.Size = new Size(w, h);
            dd.PerformLayout();
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            dd.DrawToBitmap(bmp, new Rectangle(0, 0, w, h));
            return bmp;
        }

        // Render a side-by-side visual preview of Light & Dark tray menus, the Breed submenu
        // (showing each breed's mapped personality and 可撸 / 躲手 tag), and all 8 breed mini-icons.
        internal static Bitmap RenderPreview(ContextMenuStrip menu, ToolStripMenuItem breedSub,
            TrayMenuRenderer renderer)
        {
            const int pad = 18, gap = 16;
            bool oldDark = renderer.Dark;
            try {
                renderer.ApplyTheme(false);
                using (var mainLight = CaptureDropDown(menu, renderer))
                using (var breedLight = CaptureDropDown(breedSub.DropDown, renderer)) {
                    renderer.ApplyTheme(true);
                    using (var mainDark = CaptureDropDown(menu, renderer))
                    using (var breedDark = CaptureDropDown(breedSub.DropDown, renderer)) {
                        int lightW = pad * 2 + mainLight.Width + gap + breedLight.Width;
                        int darkW = pad * 2 + mainDark.Width + gap + breedDark.Width;
                        int halfW = Math.Max(lightW, darkW);
                        int contentH = Math.Max(Math.Max(mainLight.Height, breedLight.Height),
                            Math.Max(mainDark.Height, breedDark.Height));
                        int w = halfW * 2;
                        int h = pad * 2 + contentH + 54;
                        var sheet = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                        using (var g = Graphics.FromImage(sheet)) {
                            g.SmoothingMode = SmoothingMode.AntiAlias;
                            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                            g.Clear(Color.FromArgb(236, 231, 223));
                            using (var darkHalf = new SolidBrush(Color.FromArgb(22, 22, 28)))
                                g.FillRectangle(darkHalf, halfW, 0, w - halfW, h);

                            g.DrawImage(mainLight, pad, pad);
                            g.DrawImage(breedLight, pad + mainLight.Width + gap, pad);
                            g.DrawImage(mainDark, halfW + pad, pad);
                            g.DrawImage(breedDark, halfW + pad + mainDark.Width + gap, pad);

                            for (int i = 0; i < BreedSpec.All.Length; i++) {
                                using (var ic = DrawCatHead(BreedSpec.All[i].Key, 24)) {
                                    g.DrawImage(ic, pad + i * 30, pad + contentH + 16);
                                    g.DrawImage(ic, halfW + pad + i * 30, pad + contentH + 16);
                                }
                            }
                        }
                        return sheet;
                    }
                }
            } finally {
                renderer.ApplyTheme(oldDark);
            }
        }

        public void Dispose()
        {
            foreach (var bmp in icons.Values) bmp.Dispose();
            icons.Clear();
        }
    }
}
