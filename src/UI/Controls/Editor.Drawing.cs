using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PetitBuy
{
    internal sealed partial class MainForm
    {
        private sealed partial class Editor
        {
            [DllImport("gdi32.dll")]
            private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
            [DllImport("gdi32.dll")]
            private static extern int SetBkMode(IntPtr dc, int mode);
            [DllImport("gdi32.dll")]
            private static extern int SetTextColor(IntPtr dc, int color);
            [DllImport("gdi32.dll")]
            private static extern int IntersectClipRect(IntPtr dc, int l, int t, int r, int b);
            [DllImport("gdi32.dll")]
            private static extern int SaveDC(IntPtr dc);
            [DllImport("gdi32.dll")]
            private static extern bool RestoreDC(IntPtr dc, int state);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)]
            private static extern int TabbedTextOut(IntPtr dc, int x, int y, string row, int length, int count, IntPtr tabs, int origin);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)]
            private static extern uint GetTabbedTextExtent(IntPtr dc, string row, int length, int count, IntPtr tabs);

            // 空框和多行文本统一用 EDIT 实际选中的 HFONT 量行高。GetTabbedTextExtent 的
            // 高 16 位是高度，和 DrawRows 的 GDI 绘制一致，避免缩放还原时每行偏移一像素。
            public int MeasureRowHeight()
            {
                IntPtr font = SendMessage(Handle, 0x31, IntPtr.Zero, IntPtr.Zero);
                using (var g = CreateGraphics())
                {
                    IntPtr dc = g.GetHdc();
                    IntPtr previous = SelectObject(dc, font);
                    try
                    {
                        int height = (int)(GetTabbedTextExtent(dc, "M", 1, 0, IntPtr.Zero) >> 16);
                        return height > 0 ? height : Font.Height;
                    }
                    finally
                    {
                        SelectObject(dc, previous);
                        g.ReleaseHdc(dc);
                    }
                }
            }

            private Color Blend70(Color c)
            {
                return Color.FromArgb((7 * c.R + 3 * BackColor.R) / 10, (7 * c.G + 3 * BackColor.G) / 10, (7 * c.B + 3 * BackColor.B) / 10);
            }

            // EDIT owns hit testing, IME, line breaks and scrolling. Only this code paints.
            private void DrawFrame(Graphics g)
            {
                if (ClientSize.Width <= 0 || ClientSize.Height <= 0)
                {
                    return;
                }

                var form = FindForm() as MainForm;
                if (form == null)
                {
                    return;
                }

                // Native IME composition may briefly differ from the committed snapshot.
                string value = _composing || _editing || _restoring ? Text : form._session.Document.Text;
                // Use one viewport snapshot for both layers, even at row boundaries.
                int first = ScrollRail.FirstRow, shift = ScrollRail.PixelOffset;
                g.Clear(BackColor);
                IntPtr dc = g.GetHdc();
                int state = SaveDC(dc);
                try
                {
                    SelectObject(dc, SendMessage(Handle, 0x31, IntPtr.Zero, IntPtr.Zero));
                    SetBkMode(dc, 1);
                    DrawRows(dc, first, shift, form, value);
                }
                finally
                {
                    RestoreDC(dc, state);
                    g.ReleaseHdc(dc);
                }

                form.DrawNumbers(g, first, shift, value);
                if (form._session.Active)
                {
                    ScrollRail.FadeEdges(g);
                }

                if (Focused && _lit && !ReadOnly && !_composing && !_lastCaret.IsEmpty && SelectionLength == 0)
                {
                    using (var ink = new SolidBrush(Palette("FCD560", "D59922", "CB8A17")))
                    {
                        g.FillRectangle(ink, _lastCaret);
                    }
                }
            }

            private void DrawRows(IntPtr dc, int first, int shift, MainForm form, string value)
            {
                var session = form._session;
                var document = session.Document;
                if (!Focused && value.Length == 0)
                {
                    const string hint = "输入或粘贴文案，回车分段";
                    SetTextColor(dc, ColorTranslator.ToWin32(Mix(BackColor, ForeColor, .56f)));
                    TabbedTextOut(dc, (int)Math.Round(26 * form.UiScale), 0, hint, hint.Length, 0, IntPtr.Zero, 0);
                    return;
                }

                bool progress = session.Active || session.Index > 0;
                int anchor = SelectionStart, limit = anchor + (Focused ? SelectionLength : 0);
                int height = Math.Max(1, RowHeight);
                int part = 0;
                if (progress)
                {
                    part = Array.BinarySearch(document.Offsets, GetFirstCharIndexFromLine(first));
                    if (part < 0)
                    {
                        part = Math.Max(0, ~part - 1);
                    }
                }

                for (int ln = first; ln <= first + ClientSize.Height / height; ln++)
                {
                    int begin = GetFirstCharIndexFromLine(ln);
                    if (begin < 0 || begin >= value.Length)
                    {
                        break;
                    }

                    int next = GetFirstCharIndexFromLine(ln + 1);
                    int end = next < 0 ? value.Length : Math.Min(next, value.Length);
                    while (end > begin && (value[end - 1] == '\r' || value[end - 1] == '\n'))
                    {
                        end--;
                    }

                    if (end <= begin)
                    {
                        continue;
                    }

                    Point origin = GetPositionFromCharIndex(begin);
                    if (ReadOnly)
                    {
                        origin.Y = (ln - first) * height - shift;
                    }

                    if (origin.Y >= ClientSize.Height)
                    {
                        break;
                    }

                    string row = value.Substring(begin, end - begin);
                    int right = origin.X + ((int)GetTabbedTextExtent(dc, row, row.Length, 0, IntPtr.Zero) & 65535);
                    int x = origin.X;
                    for (int a = begin; a < end;)
                    {
                        int b = end;
                        Color fg = ForeColor, bg = BackColor;
                        if (progress)
                        {
                            while (part < document.Messages.Length && document.Offsets[part] + document.Messages[part].Length <= a)
                            {
                                part++;
                            }

                            if (part < document.Messages.Length)
                            {
                                int start = document.Offsets[part];
                                if (a < start)
                                {
                                    b = Math.Min(b, start);
                                }
                                else
                                {
                                    b = Math.Min(b, start + document.Messages[part].Length);
                                    if (session.Active && part == session.Index)
                                    {
                                        bg = Blend70(Palette("956F2D", "FFDF88", "9ADFEA"));
                                    }
                                    else if (session.Sent[part])
                                    {
                                        fg = Blend70(ForeColor);
                                    }
                                }
                            }
                        }

                        if (anchor < limit)
                        {
                            if (a < anchor)
                            {
                                b = Math.Min(b, anchor);
                            }
                            else if (a < limit)
                            {
                                b = Math.Min(b, limit);
                                fg = ForeColor;
                                bg = _selection;
                            }
                        }

                        int edge = b == end ? right : GetPositionFromCharIndex(b).X;
                        DrawRun(dc, origin, row, x, edge, height, fg, bg);
                        x = edge;
                        a = b;
                    }
                }
            }

            // Clip a whole row without reshaping text at the selection boundary.
            private void DrawRun(IntPtr dc, Point origin, string row, int left, int right, int height, Color fg, Color bg)
            {
                if (right <= left)
                {
                    return;
                }

                int state = SaveDC(dc);
                try
                {
                    IntersectClipRect(dc, left, origin.Y, right, origin.Y + height);
                    if (bg != BackColor)
                    {
                        using (var g = Graphics.FromHdc(dc))
                        using (var brush = new SolidBrush(bg))
                        {
                            g.FillRectangle(brush, left, origin.Y, right - left, height);
                        }
                    }

                    SetTextColor(dc, ColorTranslator.ToWin32(fg));
                    TabbedTextOut(dc, origin.X, origin.Y, row, row.Length, 0, IntPtr.Zero, origin.X);
                }
                finally
                {
                    RestoreDC(dc, state);
                }
            }
        }
    }
}
