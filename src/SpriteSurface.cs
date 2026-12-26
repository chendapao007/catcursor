// A persistent 32-bit top-down DIB, presented in a single atomic layered-window update.
using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace CatCursorLite
{
    sealed class SpriteSurface : IDisposable
    {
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
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, uint usage,
            out IntPtr bits, IntPtr section, uint offset);
        [DllImport("kernel32.dll", EntryPoint="RtlMoveMemory")]
        static extern void Copy(IntPtr dest, IntPtr src, UIntPtr count);
        [DllImport("user32.dll", SetLastError=true)]
        static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dst, ref Point pos, ref Size size,
            IntPtr src, ref Point origin, uint colorKey, ref uint blend, uint flags);

        IntPtr dc, bitmap, prior, pixels;
        public readonly int Side, Bytes;

        public SpriteSurface(int side)
        {
            Side = side;
            Bytes = checked(side * side * 4);
            BitmapInfo info = new BitmapInfo { size = 40, width = side, height = -side, planes = 1, depth = 32 };
            dc = CreateCompatibleDC(IntPtr.Zero);
            if (dc != IntPtr.Zero)
                bitmap = CreateDIBSection(dc, ref info, 0, out pixels, IntPtr.Zero, 0);
            if (bitmap != IntPtr.Zero) prior = SelectObject(dc, bitmap);
            if (prior == IntPtr.Zero || prior == new IntPtr(-1))
            {
                Dispose();
                throw new InvalidOperationException("Could not allocate sprite DIB");
            }
        }

        public bool Present(IntPtr hwnd, IntPtr source, Rectangle screen, int x, int y)
        {
            // Clamp the source rectangle at monitor boundaries, including negative origins.
            Rectangle area = Rectangle.Intersect(new Rectangle(x, y, Side, Side), new Rectangle(Point.Empty, screen.Size));
            if (area.Width <= 0 || area.Height <= 0) return false;
            Point origin = new Point(area.X - x, area.Y - y);
            Point pos = new Point(screen.X + area.X, screen.Y + area.Y);
            Size size = area.Size;
            Copy(pixels, source, (UIntPtr)(uint)Bytes);
            // Keep the actual hit point alpha-zero even during a tug or a chase.
            Native.POINT pt;
            if (Native.GetCursorPos(out pt))
            {
                int x0 = pt.X - screen.X - x, y0 = pt.Y - screen.Y - y;
                for (int row = Math.Max(0, y0 - 1); row <= Math.Min(Side - 1, y0 + 1); row++)
                    for (int col = Math.Max(0, x0 - 1); col <= Math.Min(Side - 1, x0 + 1); col++)
                        Marshal.WriteInt32(pixels, (row * Side + col) * 4, 0);
            }
            uint blend = 0x01ff0000; // AC_SRC_OVER, 255 constant alpha, AC_SRC_ALPHA
            return UpdateLayeredWindow(hwnd, IntPtr.Zero, ref pos, ref size, dc, ref origin, 0, ref blend, 2);
        }

        public void Dispose()
        {
            if (dc != IntPtr.Zero && prior != IntPtr.Zero) SelectObject(dc, prior);
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            if (dc != IntPtr.Zero) DeleteDC(dc);
            dc = bitmap = prior = pixels = IntPtr.Zero;
        }
    }
}
