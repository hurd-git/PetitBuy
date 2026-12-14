using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PetitBuy
{
    internal sealed partial class MainForm
    {
        private static GraphicsPath EditorOutline(float w, float h, float outset)
        {
            return Soft(11 - outset, 46 - outset, w - 22 + 2 * outset, h - 108 + 2 * outset, 20 + outset);
        }

        private Color EditorEdge()
        {
            if (!_editor.ReadOnly)
            {
                if (_editor.Focused)
                {
                    return Palette("E4C362", "E3AC43", "59B9CB");
                }

                if (_editorHot)
                {
                    return Palette("95907D", "B5A480", "76B4C0");
                }
            }

            return Palette("5C564B", "D7D0B7", "A3CFD6");
        }

        private void UpdateEditorHover(Point pt)
        {
            bool inside = _editor.Bounds.Contains(pt) || _scrollRail.Bounds.Contains(pt);
            if (!inside && ClientRectangle.Contains(pt))
            {
                float z = UiScale;
                using (var path = EditorOutline(Width / z, Height / z, 1))
                {
                    inside = path.IsVisible(pt.X / z, pt.Y / z);
                }
            }

            if (_editorHot == inside)
            {
                return;
            }

            Color old = EditorEdge();
            _editorHot = inside;
            if (old != EditorEdge())
            {
                Invalidate();
            }
        }

        private void TrackEditorHover(Control display)
        {
            // Crossing the native edit, its painted surface and the scrollbar is one hover.
            foreach (Control c in new Control[]
            {
                this,
                _editor,
                display,
                _scrollRail
            })
            {
                c.MouseEnter += delegate
                {
                    UpdateEditorHover(PointToClient(Cursor.Position));
                };
                c.MouseLeave += delegate
                {
                    UpdateEditorHover(PointToClient(Cursor.Position));
                };
            }

            MouseMove += delegate (object sender, MouseEventArgs e)
            {
                UpdateEditorHover(e.Location);
            };
        }

        // The gutter is part of the editor surface, never part of the editable text.
        private void DrawNumbers(Graphics g, int first, int shift, string text)
        {
            int active = -1;
            if (_editor.Focused && !_session.Active && _editor.SelectionLength == 0)
            {
                int caret = Math.Min(_editor.SelectionStart, text.Length);
                active = caret == 0 ? 0 : text.LastIndexOf('\n', caret - 1) + 1;
            }

            float z = UiScale;
            var saved = g.Save();
            g.ScaleTransform(z, z);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using (var fmt = new StringFormat(StringFormat.GenericTypographic)
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center
            })
            using (var font = Typeface.Create(8.6f, GraphicsUnit.Pixel))
            {
                for (int row = 0; row * _editor.RowHeight - shift < _editor.Height; row++)
                {
                    int pos = _editor.GetFirstCharIndexFromLine(first + row);
                    if (pos < 0 || pos > text.Length)
                    {
                        break;
                    }

                    if (pos > 0 && text[pos - 1] != '\n')
                    {
                        continue; // wrapped continuation
                    }

                    int part = Array.BinarySearch(_session.Document.Offsets, pos);
                    float y = ((row + .5f) * _editor.RowHeight - shift) / z;
                    if (part < 0)
                    {
                        DrawDraft(g, y);
                        continue;
                    }

                    bool current = _session.Active && part == _session.Index;
                    Color face = Palette("625043", "F2E7C6", "D5EFF2"), ink = Palette("F8DEAC", "866335", "347287");
                    if (current || pos == active)
                    {
                        face = _gold;
                        ink = _iconInk;
                    }
                    else if (_session.Sent[part])
                    {
                        face = Mix(_paper, face, .58f);
                        ink = Mix(_paper, ink, .7f);
                    }

                    using (var path = Soft(1, y - 6.3f, 19, 12.6f, 6))
                    {
                        Shape(g, path, face);
                    }

                    if (current)
                    {
                        using (var tip = new GraphicsPath())
                        {
                            tip.AddBezier(18, y - 3, 24, y - 1, 24, y + 1, 18, y + 3);
                            Shape(g, tip, face);
                        }
                    }

                    string number = (part + 1).ToString();
                    var state = g.Save();
                    g.TranslateTransform(10.5f, y);
                    float factor = Math.Min(1, 16 / g.MeasureString(number, font, PointF.Empty, fmt).Width);
                    g.ScaleTransform(factor, Math.Max(.82f, factor));
                    using (var brush = new SolidBrush(ink))
                    {
                        g.DrawString(number, font, brush, PointF.Empty, fmt);
                    }

                    g.Restore(state);
                }
            }

            g.Restore(saved);
        }

        private static void DrawDraft(Graphics g, float y)
        {
            Color ink = Mix(_paper, Palette("F8DEAC", "866335", "347287"), .55f);
            using (var outline = Soft(1.5f, y - 5.8f, 18, 11.6f, 5.5f))
            using (var pen = new Pen(ink, .85f)
            {
                DashStyle = DashStyle.Dash,
                DashCap = DashCap.Round
            })
            {
                g.DrawPath(pen, outline);
            }

            DrawPlus(g, 10.5f, y, ink);
        }

        private static void DrawPlus(Graphics g, float x, float y, Color ink)
        {
            Fill(g, ink, x - 2.9f, y - .65f, 5.8f, 1.3f, .65f);
            Fill(g, ink, x - .65f, y - 2.9f, 1.3f, 5.8f, .65f);
        }

        private readonly Timer _limitTimer = new Timer();
        private readonly Motion _limitMotion;
        private readonly Stopwatch _limitClock = new Stopwatch();
        private bool _holdLimit;

        private void ShowLimit()
        {
            _holdLimit = _limitTimer.Enabled || _limitMotion.Enabled;
            _limitTimer.Stop();
            _limitClock.Restart();
            AdvanceLimit();
        }

        private void AdvanceLimit()
        {
            long ms = _limitClock.ElapsedMilliseconds;
            if (ms >= 2200 || _session.Active)
            {
                _limitMotion.Stop();
            }
            else if ((_holdLimit || ms >= 160) && ms < 2060)
            {
                _limitMotion.Stop();
                _limitTimer.Interval = (int)(2060 - ms);
                _limitTimer.Start();
            }
            else
            {
                _limitMotion.Start();
            }

            float z = UiScale;
            Invalidate(Rectangle.Ceiling(new RectangleF(42 * z, 25 * z, 123 * z, 32 * z)));
        }

        private void DrawLimit(Graphics g)
        {
            if ((!_limitMotion.Enabled && !_limitTimer.Enabled) || _session.Active)
            {
                return;
            }

            float ms = _limitClock.ElapsedMilliseconds;
            float show = _holdLimit ? 1 : Math.Min(1, ms / 100f);
            float hide = Math.Max(0, Math.Min(1, (ms - 2060) / 140f));
            float scale = 1 - .18f * (1 - show) * (1 - show) - .18f * hide * hide;
            if (!_holdLimit && ms < 160)
            {
                scale += .035f * (float)Math.Sin(Math.PI * ms / 160);
            }

            int alpha = (int)(255 * Math.Min(1, show * 2) * (1 - hide));
            var saved = g.Save();
            g.TranslateTransform(67, 53);
            g.ScaleTransform(scale, scale);
            g.TranslateTransform(-22, -24);
            using (var path = new GraphicsPath())
            {
                path.AddArc(0, 0, 19, 19, 90, 180);
                path.AddArc(93, 0, 19, 19, 270, 180);
                path.AddLine(102.5f, 19, 31, 19);
                path.AddBezier(31, 19, 27, 19, 27, 24, 22, 24);
                path.AddBezier(22, 24, 17, 24, 17, 19, 13, 19);
                path.CloseFigure();
                Shape(g, path, Color.FromArgb(alpha, C("BC5344")));
            }

            using (var font = Typeface.Create(9.2f, GraphicsUnit.Pixel))
            using (var ink = new SolidBrush(Color.FromArgb(alpha, C("FFF2D9"))))
            using (var fmt = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center
            })
            {
                g.DrawString("已达到最大字符限制", font, ink, new RectangleF(0, 0, 112, 19), fmt);
            }

            g.Restore(saved);
        }
    }
}
