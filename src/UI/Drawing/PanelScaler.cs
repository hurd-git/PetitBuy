using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace PetitBuy
{
    // 只用于设置卡片的居中缩放。源图和工作图都是预乘 Alpha，插值时不会在圆角产生黑边。
    internal sealed class PanelScaler : IDisposable
    {
        private readonly Bitmap _frame;
        private readonly int[] _columns, _top, _bottom, _row;

        public PanelScaler(Size size)
        {
            _frame = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            _columns = new int[size.Width];
            _top = new int[size.Width];
            _bottom = new int[size.Width];
            _row = new int[size.Width];
        }

        public void Dispose()
        {
            _frame.Dispose();
        }

        // 以 256 为单位，分别对 RB 和 AG 两对通道做线性插值，保留半个单位用于四舍五入。
        private static int Blend(int a, int b, int weight)
        {
            unchecked
            {
                const int mask = 0x00FF00FF;
                int rb = (a & mask) * (256 - weight) + (b & mask) * weight + 0x800080;
                int ag = ((a >> 8) & mask) * (256 - weight) + ((b >> 8) & mask) * weight + 0x800080;
                return ((rb >> 8) & mask) | (ag & ~mask);
            }
        }

        // 像素中心对齐，低 8 位是插值权重。保留相邻采样点，确保行指针始终落在位图内。
        private static int Coordinate(float offset, float step, int length)
        {
            int position = (int)(((offset + .5f) * step - .5f) * 256 + .5f);
            return Math.Max(0, Math.Min(position, (length - 2) * 256 + 255));
        }

        public void Draw(Graphics g, Bitmap source, RectangleF bounds, float opacity)
        {
            // 只处理卡片覆盖的范围，边缘预留抗锯齿像素。
            int w = source.Width, h = source.Height;
            if (w < 2 || h < 2 || bounds.Width <= 0 || bounds.Height <= 0)
            {
                return;
            }

            var crop = Rectangle.FromLTRB(
                (int)(bounds.X + bounds.Width * .11f), (int)(bounds.Y + bounds.Height * .03f),
                (int)(bounds.X + bounds.Width * .89f), (int)(bounds.Y + bounds.Height * .90f));
            crop.Intersect(new Rectangle(0, 0, w, h));
            float stepX = w / bounds.Width, stepY = h / bounds.Height;
            for (int x = crop.Left; x < crop.Right; x++)
            {
                _columns[x] = Coordinate(x - bounds.X, stepX, w);
            }

            int alpha = (int)Math.Round(opacity * 256);
            var input = source.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, source.PixelFormat);
            try
            {
                var output = _frame.LockBits(crop, ImageLockMode.WriteOnly, _frame.PixelFormat);
                try
                {
                    for (int y = crop.Top; y < crop.Bottom; y++)
                    {
                        int v = Coordinate(y - bounds.Y, stepY, h);
                        IntPtr line = IntPtr.Add(input.Scan0, (v >> 8) * input.Stride);
                        Marshal.Copy(line, _top, 0, w);
                        Marshal.Copy(IntPtr.Add(line, input.Stride), _bottom, 0, w);
                        SampleRow(crop.Left, crop.Right, v & 255, alpha);
                        Marshal.Copy(_row, crop.Left, IntPtr.Add(output.Scan0, (y - crop.Top) * output.Stride), crop.Width);
                    }
                }
                finally
                {
                    _frame.UnlockBits(output);
                }
            }
            finally
            {
                source.UnlockBits(input);
            }

            g.DrawImage(_frame, crop, crop, GraphicsUnit.Pixel);
        }

        private void SampleRow(int start, int end, int vertical, int alpha)
        {
            for (int x = start; x < end; x++)
            {
                int u = _columns[x], i = u >> 8;
                int a = _top[i], b = _top[i + 1], c = _bottom[i], d = _bottom[i + 1];
                // 大部分是纯色背景，只有笔画和边缘需要计算四个采样点。
                int pixel = a == b && a == c && a == d ? a :
                    Blend(Blend(a, b, u & 255), Blend(c, d, u & 255), vertical);
                _row[x] = alpha == 256 ? pixel : Blend(0, pixel, alpha);
            }
        }
    }
}
