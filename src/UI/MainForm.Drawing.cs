using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace PetitBuy
{
    internal sealed partial class MainForm
    {
        // Compose the application itself, excluding the covered native EDIT and the popup.
        // WM_PRINT on the entire form would also draw the native text over our painted editor.
        private Bitmap Snapshot()
        {
            var frame = new Bitmap(ClientSize.Width, ClientSize.Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(frame))
            {
                g.Clear(BackColor);
                var state = g.Save();
                OnPaint(new PaintEventArgs(g, ClientRectangle));
                g.Restore(state);
                foreach (Control c in Controls)
                {
                    if (!c.Visible || c == _settingsPanel || c == _editor || c.Width <= 0 || c.Height <= 0)
                    {
                        continue;
                    }

                    // All visible children are custom painted. Skip WM_PRINT and the
                    // extra native buffer. GDI text needs an opaque RGB surface.
                    using (var part = new Bitmap(c.Width, c.Height, PixelFormat.Format32bppRgb))
                    {
                        using (var pg = Graphics.FromImage(part))
                        using (var args = new PaintEventArgs(pg, c.ClientRectangle))
                        {
                            if (c == _statusLabel || c == _scrollRail)
                            {
                                pg.Clear(c.BackColor);
                            }

                            InvokePaint(c, args);
                        }

                        g.DrawImageUnscaled(part, c.Location);
                    }
                }
            }

            return frame;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float scale = UiScale;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.ScaleTransform(scale, scale);
            float w = Width / scale, h = Height / scale;
            if (e.ClipRectangle.Top > Height - 30 * scale && e.ClipRectangle.Left >= 40 * scale && e.ClipRectangle.Right < Width - 142 * scale)
            {
                using (var brush = new SolidBrush(_footer))
                {
                    g.FillRectangle(brush, 40, h - 30, w - 181, 30);
                }

                DrawProgress(g, w, h);
                return;
            }

            // The subtle motifs stay outside the editable text and pointer targets.
            if (_theme == 1)
            {
                var tint = C("E3E0CA");
                Star(g, 78, 12, 13, 5, tint, -12);
                var saved = g.Save();
                g.TranslateTransform(93, 29);
                g.RotateTransform(-24);
                for (int j = 0; j < 4; j++)
                {
                    Oval(g, tint, -10 + j * 5, (j == 0 || j == 3) ? -5 : -9, 4, 5);
                }

                Oval(g, tint, -7, -2, 13, 8);
                g.Restore(saved);
            }
            else if (_theme == 2)
            {
                using (var b = new SolidBrush(C("F7FFFF")))
                {
                    g.FillEllipse(b, 57, 19, 36, 10);
                    g.FillEllipse(b, 64, 13, 16, 14);
                    g.FillEllipse(b, 75, 16, 12, 11);
                }

                Star(g, 98, 11, 5, 4, C("F6C74D"), -10);
            }
            else
            {
                Star(g, 61, 17, 4, 4, C("655F50"), -8);
                Star(g, 69, 26, 2, 4, C("777064"), 10);
            }

            using (var dots = new SolidBrush(Palette("575650", "D3CFB9", "B7D8DE")))
            {
                for (float x = 22; x < w - 18; x += 4.5f)
                {
                    g.FillEllipse(dots, x, 39, 2, 2);
                }
            }

            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using (var font = Typeface.Create(15, GraphicsUnit.Pixel))
            using (var b = new SolidBrush(_cream))
            using (var fmt = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center
            })
            {
                g.DrawString(Text, font, b, new RectangleF(-10, 4, w, 36), fmt);
            }

            using (var path = EditorOutline(w, h, 0))
            using (var edge = new Pen(EditorEdge(), 2))
            {
                Shape(g, path, _paper);
                g.DrawPath(edge, path);
            }

            using (var wave = new GraphicsPath())
            {
                wave.AddLine(0, h, 0, h - 54);
                for (int k = 0; k < 5; k++)
                {
                    wave.AddBezier(k * 80, h - 54, k * 80 + 30, h - 63, k * 80 + 50, h - 45, k * 80 + 80, h - 54);
                }

                wave.AddLine(410, h - 54, 410, h);
                wave.CloseFigure();
                Shape(g, wave, _footer);
            }

            Star(g, w - 103, h - 56, 6, 5, _footer, 14);
            Star(g, w - 118, h - 55, 3, 5, _footer, -15);
            DrawProgress(g, w, h);
            DrawLimit(g);
            if (_playbackTimer.Enabled && !_session.CountingDown)
            {
                Airplane(g, 18, h - 37);
                return;
            }

            // Chat smiley; eyes narrow during a pause.
            Oval(g, _session.Active ? _gold : Palette("C1B49F", "F2C362", "A8DFE4"), 15, h - 41, 25, 24);
            Color eye = C("3A302C");
            foreach (float x in new[]
            {
                21f,
                30f
            })
            {
                Oval(g, eye, x, h - 31, 3, _session.Paused ? 1.3f : 3);
            }

            using (var p = new Pen(eye, 1.65f))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                g.DrawBezier(p, 25, h - 27, 26, h - 25, 28, h - 25, 29, h - 27);
            }
        }

        private void DrawProgress(Graphics g, float w, float h)
        {
            float length = w - 202;
            Fill(g, _muted, 48, h - 18, length, 4, 2);
            if (_session.Document.Messages == null || _session.Document.Messages.Length == 0)
            {
                return;
            }

            float progress = length * (_session.Active ? (float)_scrollRail.Progress : Math.Min(1f, _session.Index / (float)Math.Max(1, _session.Document.Messages.Length - 1)));
            if (progress >= 4)
            {
                Fill(g, _accent, 48, h - 18, progress, 4, 2);
            }

            Oval(g, _accent, 42 + progress, h - 22, 12, 12);
            Star(g, 48 + progress, h - 16, 4, 4, _footer, 0);
        }
    }
}
