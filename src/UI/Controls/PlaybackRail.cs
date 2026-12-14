using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PetitBuy
{
    internal sealed partial class MainForm
    {
        private class PlaybackRail : Control
        {
            private Editor _edit;
            private int _drag = -1;
            private readonly Motion _motion;
            private readonly Stopwatch _elapsed = new Stopwatch();
            private double _from, _to, _duration;
            // Playback moves only the buffered surface. Native EDIT scrolls its own
            // window synchronously, which can expose the old frame at row boundaries.
            private int? _playbackRow;
            public int FirstRow
            {
                get
                {
                    return _playbackRow ?? Read(0xCE);
                }
            }

            public int PixelOffset { get; private set; }

            private double Position
            {
                get
                {
                    return FirstRow + (double)PixelOffset / _edit.RowHeight;
                }
            }

            public PlaybackRail(Editor e)
            {
                _edit = e;
                DoubleBuffered = true;
                TabStop = false;
                Cursor = LinkCursor;
                _edit.ViewChanged += delegate
                {
                    if (!IsDisposed)
                    {
                        Invalidate();
                    }
                };
                _motion = new Motion(this, delegate
                {
                    if (!_motion.Enabled || !_playbackRow.HasValue)
                    {
                        return;
                    }

                    double t = Math.Min(1, _elapsed.Elapsed.TotalMilliseconds / _duration);
                    if (t >= 1)
                    {
                        _motion.Stop();
                    }

                    double eased = t * t * (3 - 2 * t);
                    MoveTo(_from + (_to - _from) * eased);
                    SetProgress(_progressFrom + (_progressTo - _progressFrom) * eased);
                });
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _motion.Dispose();
                }

                base.Dispose(disposing);
            }

            private int Read(int msg)
            {
                return ReadLineInfo(_edit.Handle, msg);
            }

            private int VisibleRows
            {
                get
                {
                    return Math.Max(1, _edit.Height / Math.Max(1, _edit.RowHeight));
                }
            }

            private int Range
            {
                get
                {
                    return Math.Max(0, Read(0xBA) - VisibleRows);
                }
            }

            private int Thumb
            {
                get
                {
                    return Math.Min(Height, Math.Max(Width * 2, Height * VisibleRows / Math.Max(1, Read(0xBA))));
                }
            }

            private int TopOfThumb
            {
                get
                {
                    return (int)Math.Round((Height - Thumb) * Math.Min(Range, Position) / Math.Max(1, Range));
                }
            }

            private void ScrollNative(int row)
            {
                int delta = row - Read(0xCE);
                if (delta != 0)
                {
                    SendMessage(_edit.Handle, 0xB6, IntPtr.Zero, (IntPtr)delta);
                }
            }

            private void MoveTo(double row)
            {
                row = Math.Max(0, Math.Min(Range, row));
                if (!_playbackRow.HasValue)
                {
                    ScrollNative((int)Math.Round(row));
                    return;
                }

                int dest = (int)row;
                int shift = (int)Math.Round((row - dest) * _edit.RowHeight);
                if (shift == _edit.RowHeight)
                {
                    dest++;
                    shift = 0;
                }

                if (dest == _playbackRow && PixelOffset == shift)
                {
                    return;
                }

                _playbackRow = dest;
                PixelOffset = shift;
                _edit.RedrawView();
            }

            public void BeginFollow()
            {
                Progress = _progressTo = 0;
                _playbackRow = Read(0xCE);
            }

            private double _progressFrom, _progressTo;
            public double Progress { get; private set; }

            private void SetProgress(double value)
            {
                if (Progress == value)
                {
                    return;
                }

                Progress = value;
                var form = (MainForm)Parent;
                int h = (int)Math.Ceiling(24 * form.UiScale);
                int left = (int)(41 * form.UiScale);
                form.Invalidate(new Rectangle(left, form.Height - h, form.Width - left - (int)(145 * form.UiScale), h));
            }

            public void Follow(int first, int last, bool animate)
            {
                _motion.Stop();
                var form = (MainForm)Parent;
                _progressFrom = Progress;
                _progressTo = form._session.Index / (double)Math.Max(1, form._session.Document.Messages.Length - 1);
                if (Capture)
                {
                    SetProgress(_progressTo);
                    return;
                }

                double spare = VisibleRows - (last - first + 1);
                _to = Math.Min(Range, Math.Max(0, first - Math.Max(0, spare) / 2));
                _from = Position;
                double distance = Math.Abs(_to - _from);
                if (!animate || distance > VisibleRows || (distance * _edit.RowHeight < 1 && _progressFrom == _progressTo))
                {
                    MoveTo(_to);
                    SetProgress(_progressTo);
                    return;
                }

                _duration = Math.Min(380, 235 + distance * 40);
                _elapsed.Restart();
                _motion.Start();
            }

            public void EndFollow(bool reset)
            {
                _motion.Stop();
                int row = reset ? 0 : FirstRow;
                _playbackRow = null;
                PixelOffset = 0;
                if (reset)
                {
                    Progress = _progressTo = 0;
                }

                ScrollNative(row);
                _edit.RedrawView();
            }

            // Ease cropped rows into the background, leaving the document ends clear.
            public void FadeEdges(Graphics g)
            {
                double pos = Position;
                Fade(g, 0, 1, pos);
                Fade(g, _edit.Height, -1, Range - pos);
            }

            private void Fade(Graphics g, int edge, int direction, double hiddenRows)
            {
                int depth = (int)Math.Round(Math.Min(.8, hiddenRows) * _edit.RowHeight);
                if (depth < 2)
                {
                    return;
                }

                var end = new Point(0, edge + direction * depth);
                using (var brush = new LinearGradientBrush(new Point(0, edge), end, _edit.BackColor, Color.FromArgb(0, _edit.BackColor)))
                {
                    brush.WrapMode = WrapMode.TileFlipXY;
                    g.FillRectangle(brush, 0, Math.Min(edge, end.Y), _edit.Width, depth);
                }
            }

            public void Scroll(int by)
            {
                _motion.Stop();
                if (_playbackRow.HasValue)
                {
                    SetProgress(_progressTo);
                }

                MoveTo(Position + by);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left)
                {
                    return;
                }

                base.OnMouseDown(e);
                _motion.Stop();
                if (_playbackRow.HasValue)
                {
                    SetProgress(_progressTo);
                }

                int offset = e.Y - TopOfThumb;
                _drag = offset >= 0 && offset < Thumb ? offset : Thumb / 2;
                Capture = true;
                OnMouseMove(e);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                if (Capture && _drag >= 0)
                {
                    MoveTo((e.Y - _drag) * (double)Range / Math.Max(1, Height - Thumb));
                }
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                Capture = false;
                _drag = -1;
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                Scroll(-Math.Sign(e.Delta) * 3);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                if (!_edit.IsHandleCreated || Range == 0)
                {
                    return;
                }

                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Fill(g, _track, Width * .35f, 0, Width * .3f, Height, Width * .15f);
                Fill(g, Capture ? _accent : _muted, Width * .18f, TopOfThumb, Width * .64f, Thumb, Width * .32f);
            }
        }
    }
}
