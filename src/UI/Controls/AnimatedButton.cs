using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PetitBuy
{
    internal sealed partial class MainForm
    {
        private class SmoothStatus : Label
        {
            public SmoothStatus()
            {
                SetStyle(ControlStyles.Selectable, true);
                TabStop = false;
                Cursor = Cursors.Arrow;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                using (var brush = new SolidBrush(ForeColor))
                using (var fmt = new StringFormat
                {
                    LineAlignment = StringAlignment.Center,
                    Trimming = StringTrimming.EllipsisCharacter
                })
                {
                    e.Graphics.DrawString(Text, Font, brush, ClientRectangle, fmt);
                }
            }
        }

        private class AnimatedButton : Button
        {
            public string Symbol;
            private bool _hot;
            private readonly Motion _motion;
            private long _transitionStart;
            private float _level, _from, _to, _hover, _shade, _pauseMix;
            private long _previous;
            private int _duration = 1;
            private bool _releaseQueued;

            public void SetPlaying(bool playing)
            {
                string next = playing ? "pause" : "play";
                if (Symbol == next)
                {
                    return;
                }

                Symbol = next;
                StartMotion();
            }

            private void StartMotion()
            {
                if (!_motion.Enabled)
                {
                    _previous = Stopwatch.GetTimestamp();
                }

                _motion.Start();
            }

            public static float Approach(float value, float goal, float step)
            {
                return value < goal ? Math.Min(value + step, goal) : Math.Max(value - step, goal);
            }

            // Reference 6.13s and 7.28s: the face darkens before the outline contracts.
            // Capture holds the pressed appearance until release, regardless of pointer position.
            private void Advance()
            {
                long now = Stopwatch.GetTimestamp();
                float dt = Math.Min(40f, (now - _previous) * 1000f / Stopwatch.Frequency);
                _previous = now;
                float hoverGoal = (_hot || _armed != null) && Enabled ? 1f : 0f, iconGoal = Symbol == "pause" ? 1f : 0f;
                _hover = Approach(_hover, hoverGoal, dt / 42);
                _pauseMix = Approach(_pauseMix, iconGoal, dt / 90);
                float ms = (now - _transitionStart) * 1000f / Stopwatch.Frequency;
                if (_releaseQueued && ms >= 60)
                {
                    float u = 60f / _duration;
                    _from = _from + (_to - _from) * u * (2 - u);
                    _to = 1;
                    _duration = 120;
                    _releaseQueued = false;
                    ms -= 60;
                    _transitionStart += Stopwatch.Frequency * 60 / 1000;
                }

                float t = Math.Min(1f, ms / _duration);
                _level = _from + (_to - _from) * t * (2 - t);
                float shadeGoal = _to < 0 ? 1f : 0f;
                _shade = Approach(_shade, shadeGoal, dt / 22);
                if (t >= 1 && _hover == hoverGoal && _pauseMix == iconGoal && _shade == shadeGoal)
                {
                    _motion.Stop();
                }

                Invalidate();
            }

            private void Animate()
            {
                float target = !Enabled ? 0f : _armed != null ? -1f : _hot ? 1f : 0f;
                if (target == _to)
                {
                    _releaseQueued = false;
                    return;
                }

                if (_motion.Enabled)
                {
                    Advance();
                }

                if (target == 1 && _to == -1 && (Stopwatch.GetTimestamp() - _transitionStart) * 1000.0 / Stopwatch.Frequency < 60)
                {
                    _releaseQueued = true;
                    return;
                }

                _releaseQueued = false;
                _from = _level;
                _to = target;
                _duration = target < 0 ? 118 : target > 0 ? (_from < 0 ? 120 : 105) : 90;
                _transitionStart = Stopwatch.GetTimestamp();
                StartMotion();
            }

            public AnimatedButton(string s)
            {
                Symbol = s;
                Cursor = LinkCursor;
                TabStop = false;
                DoubleBuffered = true;
                SetStyle(ControlStyles.Opaque | ControlStyles.AllPaintingInWmPaint, true);
                _motion = new Motion(this, Advance);
                EnabledChanged += delegate
                {
                    if (!Enabled)
                    {
                        _hot = false;
                    }

                    Animate();
                };
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _motion.Dispose();
                }

                base.Dispose(disposing);
            }

            private string _armed;

            private void CancelPress()
            {
                _armed = null;
                if (Capture)
                {
                    Capture = false;
                }

                Animate();
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x21 && (Symbol == "play" || Symbol == "pause" || Symbol == "stop" || Symbol == "keys"))
                {
                    m.Result = (IntPtr)3;
                    return;
                }

                if (m.Msg == 0x201 || m.Msg == 0x203 || m.Msg == 0x200 || m.Msg == 0x202)
                {
                    int xy = unchecked((int)m.LParam.ToInt64());
                    bool inside = ClientRectangle.Contains((short)xy, (short)(xy >> 16));
                    if (m.Msg == 0x201 || m.Msg == 0x203)
                    {
                        if (Enabled && inside)
                        {
                            ((MainForm)FindForm()).LeaveEditor();
                            _armed = Symbol;
                            Capture = true;
                            _hot = true;
                            Animate();
                        }

                        return;
                    }

                    if (m.Msg == 0x202)
                    {
                        // 按住拖出时保留按压外观，松开时再判断命中。期间若播放自然结束，
                        // 按钮可能已经从暂停变回播放，需要核对按下时的动作以免误重启。
                        bool fire = Capture && _armed == Symbol && Enabled && inside;
                        _hot = inside;
                        CancelPress();
                        if (fire)
                        {
                            OnClick(EventArgs.Empty);
                        }

                        return;
                    }

                    if (_armed != null)
                    {
                        return;
                    }
                }

                if (m.Msg == 0x1F || m.Msg == 0x215 || (m.Msg == 10 && m.WParam == IntPtr.Zero))
                {
                    if (_armed != null)
                    {
                        _hot = false;
                        CancelPress();
                    }
                }

                base.WndProc(ref m);
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                _hot = true;
                Animate();
                base.OnMouseEnter(e);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                _hot = false;
                if (_armed == null)
                {
                    Animate();
                }

                base.OnMouseLeave(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(BackColor);
                float u = Height / 40f;
                g.TranslateTransform(Width / 2f, Height / 2f);
                g.ScaleTransform(u, u);
                PaintButton(g, Symbol, Enabled, _level, _hover, _shade, _pauseMix, Width / u - 4);
            }
        }
    }
}
