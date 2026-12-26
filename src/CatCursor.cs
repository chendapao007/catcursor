// Cat-ear resize cursors. Artwork is in design/CursorSheet.cs coordinates.
// The system selects the cursor for the control; only the chevrons rotate.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace CatCursorLite
{
    static class CatCursor
    {
        public const uint NWSE = 32642, NESW = 32643, WE = 32644, NS = 32645, Move = 32646;
        public static readonly uint[] Ids = { WE, NS, NWSE, NESW, Move };
        static readonly Color Ink = Color.FromArgb(16, 15, 18);
        static readonly Color Gold = Color.FromArgb(255, 189, 57);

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

        static Pen Stroke(Color color, float width)
        {
            return new Pen(color, width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        }

        static void Arrows(Graphics g, float angle, bool pressed)
        {
            GraphicsState state = g.Save();
            g.RotateTransform(angle);
            float gap = (Math.Abs(angle) == 45 ? 1.5f : 0) + (pressed ? 0.9f : 0);
            using (Pen rim = Stroke(Color.White, 7.6f))
            using (Pen border = Stroke(Ink, 4.7f))
            using (Pen fill = Stroke(Gold, 1.95f))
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

        static void Head(Graphics g, bool pressed)
        {
            using (GraphicsPath path = new GraphicsPath())
            using (Pen outline = Stroke(Color.White, 3.6f))
            using (SolidBrush ink = new SolidBrush(Ink))
            using (SolidBrush eyes = new SolidBrush(Gold))
            using (Pen lids = Stroke(Gold, 1.4f))
            {
                path.AddBezier(-6,-1,-6,-3,-6,-7,-5,-7);
                path.AddBezier(-5,-7,-4,-7,-2,-5,-1.5f,-4.5f);
                path.AddLine(-1.5f,-4.5f,1.5f,-4.5f);
                path.AddBezier(1.5f,-4.5f,2,-5,4,-7,5,-7);
                path.AddBezier(5,-7,6,-7,6,-3,6,-1);
                path.AddBezier(6,-1,7,3,4,5.5f,0,5.5f);
                path.AddBezier(0,5.5f,-4,5.5f,-7,3,-6,-1);
                path.CloseFigure();
                g.DrawPath(outline, path);
                g.FillPath(ink, path);
                for (int d = -1; d <= 1; d += 2)
                {
                    float x = 2.4f * d;
                    if (pressed) g.DrawLine(lids, x - d * 1.1f, 0.45f, x + d * 1.1f, -0.4f);
                    else g.FillEllipse(eyes, x - 1.06f, -1.52f, 2.12f, 3.04f);
                }
            }
        }

        internal static Bitmap Draw(uint id, bool pressed, int side)
        {
            using (Bitmap large = new Bitmap(side * 4, side * 4, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(large))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TranslateTransform(side * 2, side * 2);
                    g.ScaleTransform(side / 10f, side / 10f);
                    if (id == WE || id == Move) Arrows(g, 0, pressed);
                    if (id == NS || id == Move) Arrows(g, 90, pressed);
                    if (id == NWSE || id == NESW) Arrows(g, id == NWSE ? 45 : -45, pressed);
                    Head(g, pressed);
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
            int side = Math.Max(40, Math.Min(160, (GetSystemMetrics(13) * 5 / 8) * 2)); // SM_CXCURSOR
            Info info = new Info { x = side / 2, y = side / 2 };
            try
            {
                using (Bitmap image = Draw(id, pressed, side))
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
