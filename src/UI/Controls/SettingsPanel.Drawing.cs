using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace PetitBuy
{
    internal sealed partial class MainForm
    {
        private sealed partial class SettingsPanel
        {
            private static void Caption(Graphics g, string text, Color ink, float size, float x, float y, float width, bool center)
            {
                using (var f = Typeface.Create(size, GraphicsUnit.Pixel))
                using (var b = new SolidBrush(ink))
                using (var fmt = new StringFormat(StringFormatFlags.NoWrap)
                {
                    Alignment = center ? StringAlignment.Center : StringAlignment.Near,
                    LineAlignment = StringAlignment.Center
                })
                {
                    g.DrawString(text, f, b, new RectangleF(x, y - 15, width, 30), fmt);
                }
            }

            private void TimeRow(Graphics g, float y, Field field)
            {
                bool active = _numeric == field;
                int index = field == Field.Message ? 0 : 1;
                float hot = _hoverLevel[index], push = _pushLevel[index];
                Color strip = Palette("4C4B45", "E2E2CA", "CBE7EA");
                Color label = Palette("FFFBD8", "6C573A", "204F65");
                Color slider = Palette("F6CA64", "D4A536", "399DB3");
                Color rail = Palette("68655A", "D2CFB7", "B0D8DD");
                Color cap = Palette("322F2A", "52493A", "24566C");
                Color ink = Palette("FFF3C9", "FFFCE6", "F4FFFF");
                strip = Mix(strip, slider, .08f * (active ? 1 : hot) + .07f * push);
                using (var p = Soft(RowLeft, y - 15.5f, RowWidth, 31, 12))
                {
                    Shape(g, p, strip);
                }

                Caption(g, field == Field.Message ? "消息间隔" : "回车间隔", label, 11.2f, 74, y + .5f, 62, false);
                float fraction = (Value(field) - Minimum(field)) / (float)(Maximum(field) - Minimum(field));
                float knob = TrackLeft + (TrackRight - TrackLeft) * fraction;
                Fill(g, rail, TrackLeft - 2, y - 2, TrackRight - TrackLeft + 4, 4, 2);
                Fill(g, slider, TrackLeft - 2, y - 2, knob - TrackLeft + 4, 4, 2);
                float r = 5.5f + .7f * hot - 1.2f * push;
                Oval(g, slider, knob - r, y - r, 2 * r, 2 * r);
                Oval(g, Palette("FFF1AD", "FFE076", "BDF9FF"), knob - 1.65f, y - 1.65f, 3.3f, 3.3f);
                using (var p = Soft(ValueLeft, y - 7, CapWidth, 14, 4))
                {
                    Shape(g, p, active && _fresh ? slider : Mix(cap, slider, .12f * hot + .08f * push));
                    if (active)
                    {
                        using (var pen = new Pen(slider, 1.2f))
                        {
                            g.DrawPath(pen, p);
                        }
                    }
                }

                string value = active ? _digits : Value(field).ToString();
                if (active && _fresh)
                {
                    ink = _theme == 2 ? Color.White : C("423627");
                }

                Caption(g, value, ink, 9.4f, ValueLeft + 2, y + .4f, 34, true);
                Caption(g, "ms", ink, 7.8f, ValueLeft + 35, y + .8f, 19, true);
                if (active && !_fresh)
                {
                    float width;
                    using (var f = Typeface.Create(9.4f, GraphicsUnit.Pixel))
                    {
                        width = g.MeasureString(value, f, PointF.Empty, StringFormat.GenericTypographic).Width;
                    }

                    Fill(g, slider, ValueLeft + 20 + width / 2, y - 4.5f, 1, 9, .5f);
                }
            }

            private void Row(Graphics g, float y, Binding item)
            {
                bool play = item == OwnerForm._playKey, active = _editing == item;
                Color strip = Palette("4C4B45", "E2E2CA", "CBE7EA");
                Color label = Palette("FFFBD8", "6C573A", "204F65");
                Color mark = Palette("FFDB78", "A37B39", "38859A");
                Color cap = Palette("322F2A", "52493A", "24566C");
                Color ink = Palette("FFF3C9", "FFFCE6", "F4FFFF");
                int index = play ? 3 : 2;
                float hot = _hoverLevel[index], push = _pushLevel[index];
                strip = Mix(strip, mark, .11f * (active ? 1 : hot) + .12f * push);
                using (var p = Soft(RowLeft, y - 14, RowWidth, 28, 12))
                {
                    Shape(g, p, strip);
                    if (active)
                    {
                        using (var pen = new Pen(mark, 1.4f))
                        {
                            g.DrawPath(pen, p);
                        }
                    }
                }

                if (play)
                {
                    var s = g.Save();
                    g.TranslateTransform(80, y);
                    g.ScaleTransform(.5f, .5f);
                    PlayGlyph(g, mark);
                    g.Restore(s);
                }
                else
                {
                    using (var p = Soft(75.5f, y - 4.5f, 9, 9, 2.5f))
                    {
                        Shape(g, p, mark);
                    }
                }

                string name = active ? "请按新键" : item.Bound ? HotkeyRules.KeyName(item.Key) : "未绑定";
                float size = active || !item.Bound ? 8.8f : 9.5f;
                float width;
                using (var font = Typeface.Create(size, GraphicsUnit.Pixel))
                {
                    width = Math.Max(23, g.MeasureString(name, font, PointF.Empty, StringFormat.GenericTypographic).Width + 9);
                }

                if (width > 137)
                {
                    size *= 132 / width;
                    width = 137;
                }

                string title = play ? (width > 124 ? "播放 / 暂停" : "开始 / 暂停 / 继续") : "停止并重置";
                Caption(g, title, label, 11.1f, 93, y + .5f, 230 - width, false);
                if (active)
                {
                    cap = mark;
                    ink = _theme == 0 ? C("413622") : Color.White;
                }
                else if (!item.Bound)
                {
                    cap = Mix(strip, _muted, .6f);
                    ink = Mix(cap, _cream, .82f);
                }
                else
                {
                    cap = Mix(cap, mark, .22f * hot + .08f * push);
                }

                float left = Math.Min(CapCenter - width / 2, 326 - width);
                using (var key = Soft(left, y - 6.5f, width, 13, 3.9f))
                {
                    Shape(g, key, cap);
                }

                Caption(g, name, ink, size, left, y + .45f, width, true);
            }

            private static void WinterFlake(Graphics g, float x, float y, float radius, Color ink)
            {
                var s = g.Save();
                g.TranslateTransform(x, y);
                g.RotateTransform(14);
                using (var pen = new Pen(ink, radius * .18f))
                {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    for (int i = 0; i < 6; i++)
                    {
                        g.RotateTransform(60);
                        g.DrawLine(pen, 0, 0, 0, -radius);
                        g.DrawLine(pen, 0, -.5f * radius, .26f * radius, -.76f * radius);
                        g.DrawLine(pen, 0, -.5f * radius, -.26f * radius, -.76f * radius);
                    }
                }

                g.Restore(s);
            }

            private static void PanelTrim(Graphics g, Color surface)
            {
                Color waveColor = Palette("494843", "E5DFC5", "C8E7EF");
                Color silhouette = Palette("5C584C", "D4CBA6", "A3D5E4");
                using (var wave = new GraphicsPath())
                {
                    wave.AddLine(44, 211, 44, 180);
                    for (int x = 44; x < 354; x += 52)
                    {
                        wave.AddBezier(x, 180, x + 21, 172, x + 31, 188, x + 52, 180);
                    }

                    wave.AddLine(356, 180, 356, 211);
                    wave.CloseFigure();
                    Shape(g, wave, waveColor);
                }

                if (_theme == 0)
                {
                    Star(g, 275, 178, 10, 5, silhouette, 14);
                    Star(g, 259, 175, 4.3f, 5, silhouette, -10);
                }
                else if (_theme == 1)
                {
                    Oval(g, silhouette, 265, 167, 19, 19);
                    Oval(g, surface, 262, 165, 16, 15);
                    Star(g, 265, 174, 4, 4, silhouette, -7);
                }
                else
                {
                    WinterFlake(g, 275, 178, 9, silhouette);
                }

                Star(g, 292, 176, 3.5f, 4, silhouette, 10);
                Oval(g, silhouette, 251, 180, 2.2f, 2.2f);
            }

            private void DrawPanel(Graphics g, MainForm form)
            {
                Color surface = Palette("41403C", "EEECD5", "E2F4F3");
                Color rule = Palette("565550", "D7D1B8", "B7D9DF");
                Color glint = Palette("F5CB65", "D8A941", "56ACBE");
                using (var p = Card())
                {
                    Shape(g, p, surface);
                    var state = g.Save();
                    g.SetClip(p);
                    g.TranslateTransform(0, 28);
                    PanelTrim(g, surface);
                    g.Restore(state);
                }

                if (_feedback == null)
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Star(g, 200 + side * 26, 28, 3.7f, 4, glint, side * 9);
                        Oval(g, glint, 199 + side * 33, 28, 2, 2);
                    }
                }

                if (_feedback == null)
                {
                    Caption(g, "设置", _cream, 14.2f, 72, 29, 256, true);
                }
                else
                {
                    Caption(g, _feedback, _accent, 10, 112, 29, 176, true);
                }

                TimeRow(g, MessageY, Field.Message);
                TimeRow(g, EnterY, Field.Enter);
                for (int x = 74; x <= 326; x += 4)
                {
                    if (Math.Abs(200 - x) > 24)
                    {
                        Oval(g, rule, x - .72f, 123, 1.44f, 1.44f);
                    }
                }

                Caption(g, "快捷键", _accent, 10.3f, 74, 124, 252, true);
                Row(g, StopY, form._stopKey);
                Row(g, PlayY, form._playKey);
            }

            private void DrawHint(Graphics g, float opacity)
            {
                // 提示位置固定，缓存带描边的文字，动画只改变整层透明度。
                int x = Width * 3 / 8, y = Height * 9 / 10;
                if (_hint == null)
                {
                    _hint = new Bitmap(Width - 2 * x, Height - y, PixelFormat.Format32bppPArgb);
                    using (var text = Graphics.FromImage(_hint))
                    {
                        text.SmoothingMode = SmoothingMode.AntiAlias;
                        text.TranslateTransform(-x, -y);
                        text.ScaleTransform(Width / 400f, Height / 250f);
                        PaintHint(text);
                    }
                }

                if (opacity >= 1)
                {
                    g.DrawImageUnscaled(_hint, x, y);
                    return;
                }

                using (var attr = new ImageAttributes())
                {
                    attr.SetColorMatrix(new ColorMatrix { Matrix33 = opacity });
                    g.DrawImage(_hint, new Rectangle(x, y, _hint.Width, _hint.Height),
                        0, 0, _hint.Width, _hint.Height, GraphicsUnit.Pixel, attr);
                }
            }

            private static void PaintHint(Graphics g)
            {
                const string hint = "点击空白区域关闭";
                using (var f = Typeface.Create(9.5f, GraphicsUnit.Pixel))
                using (var path = new GraphicsPath())
                using (var fmt = new StringFormat
                {
                    Alignment = StringAlignment.Center,
                    LineAlignment = StringAlignment.Center
                })
                using (var outline = new Pen(Color.FromArgb(110, 47, 40, 29), 1.6f)
                {
                    LineJoin = LineJoin.Round
                })
                using (var fill = new SolidBrush(Color.FromArgb(230, 255, 251, 220)))
                {
                    path.AddString(hint, f.FontFamily, (int)f.Style, f.Size, new PointF(200, 235), fmt);
                    g.DrawPath(outline, path);
                    g.FillPath(fill, path);
                }
            }
        }
    }
}
