using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PetitBuy
{
    internal sealed partial class MainForm
    {
        private static GraphicsPath Round(float x, float y, float w, float h, float r)
        {
            var path = new GraphicsPath();
            float d = r * 2;
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static void Fill(Graphics g, Color c, float x, float y, float w, float h, float r)
        {
            using (var b = new SolidBrush(c))
            using (var path = Round(x, y, w, h, r))
            {
                g.FillPath(b, path);
            }
        }

        private static void Shape(Graphics g, GraphicsPath p, Color color)
        {
            using (var b = new SolidBrush(color))
            {
                g.FillPath(b, p);
            }
        }

        private static void Oval(Graphics g, Color c, float x, float y, float w, float h)
        {
            using (var b = new SolidBrush(c))
            {
                g.FillEllipse(b, x, y, w, h);
            }
        }

        // Wide middle and gently curved sides like the game's soft rectangular buttons.
        private static GraphicsPath Soft(float x, float y, float w, float h, float radius)
        {
            var p = new GraphicsPath();
            float r = Math.Min(Math.Min(w, h) * .5f, radius), a = .78f * r;
            p.StartFigure();
            p.AddLine(x + r, y, x + w - r, y);
            p.AddBezier(x + w - r, y, x + w - r + a, y, x + w, y + r - a, x + w, y + r);
            p.AddLine(x + w, y + r, x + w, y + h - r);
            p.AddBezier(x + w, y + h - r, x + w, y + h - r + a, x + w - r + a, y + h, x + w - r, y + h);
            p.AddLine(x + w - r, y + h, x + r, y + h);
            p.AddBezier(x + r, y + h, x + r - a, y + h, x, y + h - r + a, x, y + h - r);
            p.AddLine(x, y + h - r, x, y + r);
            p.AddBezier(x, y + r, x, y + r - a, x + r - a, y, x + r, y);
            p.CloseFigure();
            return p;
        }

        private static void Star(Graphics g, float x, float y, float r, int n, Color c, float tilt)
        {
            var state = g.Save();
            g.TranslateTransform(x, y);
            g.RotateTransform(tilt);
            using (var p = new GraphicsPath())
            {
                for (int j = 0; j < n; j++)
                {
                    double a = 2 * Math.PI * j / n, delta = Math.PI / n;
                    Func<double, float, PointF> pt = (t, size) => new PointF((float)Math.Sin(t) * size, -(float)Math.Cos(t) * size);
                    float inner = r * (n == 4 ? .36f : .6f);
                    p.AddBezier(pt(a - delta, inner), pt(a - .23, r * 1.16f), pt(a + .23, r * 1.16f), pt(a + delta, inner));
                }

                p.CloseFigure();
                Shape(g, p, c);
            }

            g.Restore(state);
        }

        private static void Badge(Graphics g, float hover, float press)
        {
            Func<string, Color> tint = hex => Mix(Mix(C(hex), Color.White, .13f * hover), _iconInk, .23f * press);
            if (_theme == 0)
            {
                // Star fruit with a two-leaf sprout and inset sparkle.
                Star(g, 0, 3, 18, 5, tint("A86D2B"), -9);
                Star(g, 0, 3, 15.5f, 5, tint("F6C74D"), -9);
                Star(g, -1, 2, 9, 5, tint("FFE988"), -9);
                Star(g, -1, 2, 5, 4, tint("FFFBD8"), 0);
                var s = g.Save();
                g.TranslateTransform(-1, -11);
                g.RotateTransform(26);
                Oval(g, tint("ACBE4B"), -12, -5, 13, 7);
                g.RotateTransform(-49);
                Oval(g, tint("D2DF63"), 0, -5, 12, 7);
                g.Restore(s);
                Star(g, 15, -7, 5, 4, tint("FFFBD8"), 10);
            }
            else if (_theme == 1)
            {
                Oval(g, tint("7DAAA5"), -12, -15, 29, 30);
                Oval(g, _brown, -19, -18, 28, 27);
                Star(g, -7, 4, 8, 4, tint("E9B346"), -10);
                Star(g, -12, -9, 4, 4, tint("EFCA67"), 9);
            }
            else
            {
                Oval(g, tint("315778"), -18, -18, 36, 36);
                using (var pen = new Pen(tint("FFFBE5"), 3.2f))
                {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    for (int j = 0; j < 6; j++)
                    {
                        g.RotateTransform(60);
                        g.DrawLine(pen, 0, 0, 0, -13);
                        g.DrawLine(pen, 0, -7, 4, -10);
                        g.DrawLine(pen, 0, -7, -4, -10);
                    }
                }

                Oval(g, tint("A8DFE4"), -3, -3, 6, 6);
            }
        }

        // Coordinates measured in the supplied JPEGs; normalized at draw time.
        private static void Contour(Graphics g, Color c, float x, float y, float w, float h, float sourceW, float sourceH, params float[] xy)
        {
            var pts = new PointF[xy.Length / 2];
            for (int i = 0; i < pts.Length; i++)
            {
                pts[i] = new PointF(x + w * xy[2 * i] / sourceW, y + h * xy[2 * i + 1] / sourceH);
            }

            using (var p = new GraphicsPath())
            {
                p.AddClosedCurve(pts, .48f);
                Shape(g, p, c);
            }
        }

        // 播放和停止按钮使用 168 × 110 的轮廓，右上角三个按钮使用 138 × 112 的轮廓。
        // 两组曲线的上下弧度不同，缩放时由 Contour 分别映射到目标尺寸。
        private static void ChatFace(Graphics g, Color c, float w)
        {
            Contour(g, c, -w / 2, -18, w, 36, 168, 110, 0, 55, 3, 36, 10, 21, 23, 9, 42, 3, 66, 0, 102, 0, 128, 3, 146, 9, 159, 21, 166, 38, 168, 55, 165, 73, 158, 89, 146, 101, 123, 108, 85, 110, 46, 109, 21, 101, 9, 89, 2, 72);
        }

        private static void CloseFace(Graphics g, Color c, float w)
        {
            Contour(g, c, -w / 2, -18, w, 36, 138, 112, 0, 56, 4, 37, 16, 20, 34, 8, 60, 1, 87, 0, 108, 6, 125, 20, 135, 39, 138, 56, 134, 75, 122, 93, 103, 105, 79, 111, 52, 111, 29, 105, 12, 92, 3, 76);
        }

        private static void Cross(Graphics g, Color ink)
        {
            Contour(g, ink, -9.8f, -10, 20.8f, 20, 64, 62, 0, 11, 3, 4, 10, 0, 18, 1, 26, 5, 32, 10, 39, 5, 48, 0, 56, 1, 62, 6, 64, 12, 61, 20, 54, 31, 61, 41, 64, 50, 61, 57, 55, 61, 48, 62, 40, 58, 32, 52, 23, 59, 15, 62, 7, 61, 1, 55, 0, 48, 4, 40, 10, 31, 3, 21);
        }

        private static void Airplane(Graphics g, float x, float y)
        {
            using (var p = new GraphicsPath())
            {
                p.AddBezier(2, 20, 0, 21, 0, 26, 3, 28);
                p.AddBezier(3, 28, 7, 31, 11, 35, 15, 32);
                p.AddLine(15, 32, 38, 19);
                p.AddBezier(38, 19, 42, 17, 42, 20, 39, 23);
                p.AddLine(39, 23, 23, 36);
                p.AddBezier(23, 36, 20, 39, 20, 47, 21, 51);
                p.AddBezier(21, 51, 23, 56, 28, 52, 33, 46);
                p.AddLine(33, 46, 47, 54);
                p.AddBezier(47, 54, 52, 57, 57, 55, 58, 50);
                p.AddLine(58, 50, 65, 8);
                p.AddBezier(65, 8, 66, 1, 62, -1, 55, 1);
                p.CloseFigure();
                var state = g.Save();
                g.TranslateTransform(x, y);
                g.ScaleTransform(.30f, .30f);
                Shape(g, p, _accent);
                g.Restore(state);
            }
        }

        private static void PlayGlyph(Graphics g, Color ink)
        {
            using (var p = new GraphicsPath())
            {
                p.AddBezier(-7, -7, -7, -11, -4, -11, 0, -8);
                p.AddLine(0, -8, 9, -2.7f);
                p.AddBezier(9, -2.7f, 12, -1, 12, 1, 9, 2.7f);
                p.AddLine(9, 2.7f, 0, 8);
                p.AddBezier(0, 8, -4, 11, -7, 11, -7, 7);
                p.CloseFigure();
                Shape(g, p, ink);
            }
        }

        private static void PaintButton(Graphics g, string id, bool enabled, float level, float hover, float press, float pauseMix, float w)
        {
            // 168 px resting, 176 hovered, 160 pressed in the 120 fps reference.
            float scale = 1f + level / 21f;
            g.ScaleTransform(scale, scale);
            if (id == "skin")
            {
                Badge(g, hover, press);
                return;
            }

            bool main = id == "play" || id == "pause";
            Color face = main ? _gold : Palette("362E2B", "54493A", "24566C"), ink = main ? _iconInk : Palette("FFFBD8", "FFFBE2", "EBFCFF");
            face = Mix(face, main ? Palette("F1D178", "F6D679", "C3F3F5") : Palette("57483D", "70604A", "38788D"), hover);
            ink = Mix(ink, main ? Palette("A88360", "A88360", "557C88") : Palette("D4D1CB", "F5E3B6", "C3EEF5"), hover);
            ink = Mix(ink, main ? Palette("87694E", "87694E", "416572") : Palette("ABA79F", "C6B597", "94C3D2"), press);
            face = Mix(face, main ? Palette("D5B252", "D9B34F", "88C4CB") : Palette("302825", "40362C", "193E53"), press);
            if (!enabled)
            {
                face = Palette("625E56", "CFC9AF", "A4C7CF");
                ink = Palette("B1AA96", "918A73", "698B96");
            }

            if (id == "x" || id == "min" || id == "keys")
            {
                CloseFace(g, face, w);
                if (id == "keys")
                {
                    var saved = g.Save();
                    for (int j = 0; j < 8; j++)
                    {
                        g.RotateTransform(45);
                        using (var tooth = Soft(-2.65f, -12, 5.3f, 6, 2))
                        {
                            Shape(g, tooth, ink);
                        }
                    }

                    g.Restore(saved);
                    Oval(g, ink, -9.5f, -9.5f, 19, 19);
                    Oval(g, face, -4.4f, -4.4f, 8.8f, 8.8f);
                    return;
                }

                if (id == "min")
                {
                    Fill(g, ink, -9, -2.7f, 18, 5.4f, 2.7f);
                    return;
                }

                Cross(g, ink);
                return;
            }

            ChatFace(g, face, w);
            if (main && pauseMix < 1)
            {
                Color playInk = Color.FromArgb((int)Math.Round(255 * (1 - pauseMix)), ink);
                PlayGlyph(g, playInk);
            }

            if (main && pauseMix > 0)
            {
                Color pauseInk = Color.FromArgb((int)Math.Round(255 * pauseMix), ink);
                Fill(g, pauseInk, -8, -9, 6, 18, 3);
                Fill(g, pauseInk, 2, -9, 6, 18, 3);
            }

            if (!main)
            {
                using (var p = Soft(-8, -8, 16, 16, 4))
                {
                    Shape(g, p, ink);
                }
            }
        }
    }
}
