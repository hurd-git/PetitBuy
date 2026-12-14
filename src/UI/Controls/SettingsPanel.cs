using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace PetitBuy
{
    internal sealed partial class MainForm
    {
        private sealed partial class SettingsPanel : Control
        {
            private readonly Motion _animation, _rowMotion;
            private readonly float[] _hoverLevel = new float[4], _pushLevel = new float[4];
            private long _lastRowFrame;
            private bool _dirty;
            private readonly Stopwatch _elapsed = new Stopwatch();
            private Bitmap _blurred, _panel;
            private bool _closing, _outside;
            private Binding _editing, _hover, _pressed;
            private string _feedback;
            public bool Listening
            {
                get
                {
                    return _editing != null;
                }
            }

            private MainForm OwnerForm
            {
                get
                {
                    return (MainForm)Parent;
                }
            }

            private float _amount, _initial;

            public SettingsPanel()
            {
                Visible = false;
                TabStop = false;
                DoubleBuffered = true;
                AccessibleName = "设置";
                SetStyle(ControlStyles.Selectable, true);
                SetStyle(ControlStyles.Opaque, true);
                _animation = new Motion(this, Advance);
                _rowMotion = new Motion(this, AdvanceRows);
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x21)
                {
                    m.Result = (IntPtr)3;
                    return;
                }

                if (m.Msg == 0x20A)
                {
                    return;
                }

                base.WndProc(ref m);
            }

            private void ReleaseFrames()
            {
                _rowMotion.Stop();
                Array.Clear(_hoverLevel, 0, 4);
                Array.Clear(_pushLevel, 0, 4);
                if (_blurred != null)
                {
                    _blurred.Dispose();
                }

                if (_panel != null)
                {
                    _panel.Dispose();
                }

                _blurred = _panel = null;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _animation.Dispose();
                    _rowMotion.Dispose();
                    ReleaseFrames();
                }

                base.Dispose(disposing);
            }

            private static Bitmap Resample(Bitmap source, int w, int h)
            {
                var result = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(result))
                using (var edges = new ImageAttributes())
                {
                    edges.SetWrapMode(WrapMode.TileFlipXY);
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(source, new Rectangle(0, 0, w, h), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, edges);
                }

                return result;
            }

            // 打开时只截取并模糊一次背景。面板可见时发送仍可继续，收起后由主窗体重绘实时进度。
            private void Prepare()
            {
                ReleaseFrames();
                var form = (MainForm)Parent;
                using (var sharp = form.Snapshot())
                using (var mid = Resample(sharp, 168, 105))
                using (var small = Resample(mid, 96, 60))
                {
                    _blurred = Resample(small, Width, Height);
                }

                using (var g = Graphics.FromImage(_blurred))
                using (var b = new SolidBrush(Color.FromArgb(_theme == 0 ? 111 : 96, 18, 17, 15)))
                {
                    g.FillRectangle(b, ClientRectangle);
                }

                _panel = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
                Redraw();
            }

            private void AnimateRows()
            {
                if (_panel != null && !_rowMotion.Enabled && !_closing)
                {
                    _lastRowFrame = Stopwatch.GetTimestamp();
                    _rowMotion.Start();
                }
            }

            private void Redraw()
            {
                if (_panel == null)
                {
                    return;
                }

                AnimateRows();
                _dirty = true;
                Invalidate();
            }

            // Merge mouse-move events between frames. Positions track input directly,
            // while each row's tint and knob radius approach their new state.
            private void AdvanceRows()
            {
                if (_panel == null || _closing)
                {
                    _rowMotion.Stop();
                    return;
                }

                long now = Stopwatch.GetTimestamp();
                float dt = (now - _lastRowFrame) * 1000f / Stopwatch.Frequency;
                _lastRowFrame = now;
                bool moving = false, changed = false;
                for (int k = 0; k < 4; k++)
                {
                    bool time = k < 2;
                    var field = k == 0 ? Field.Message : Field.Enter;
                    var item = k == 2 ? OwnerForm._stopKey : OwnerForm._playKey;
                    float down = (time ? _dragging == field || _downTime == field : _pressed == item) ? 1 : 0;
                    float hot = (down > 0 || (time ? _overTime == field : _hover == item)) ? 1 : 0;
                    float h = AnimatedButton.Approach(_hoverLevel[k], hot, dt / 60);
                    float p = AnimatedButton.Approach(_pushLevel[k], down, dt / (down > 0 ? 45 : 90));
                    changed |= h != _hoverLevel[k] || p != _pushLevel[k];
                    moving |= h != hot || p != down;
                    _hoverLevel[k] = h;
                    _pushLevel[k] = p;
                }

                if (!moving)
                {
                    _rowMotion.Stop();
                }

                if (changed)
                {
                    _dirty = true;
                }

                if (_dirty)
                {
                    Invalidate();
                }
            }

            private Rectangle _panelBounds;

            private void PaintPanel(Rectangle bounds)
            {
                using (var g = Graphics.FromImage(_panel))
                {
                    g.Clear(Color.Transparent);
                    g.TranslateTransform(bounds.X, bounds.Y);
                    g.ScaleTransform(bounds.Width / 400f, bounds.Height / 250f);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    DrawPanel(g, OwnerForm);
                }

                _panelBounds = bounds;
                _dirty = false;
            }

            public void OpenPanel()
            {
                if (Visible)
                {
                    return;
                }

                _amount = 0;
                _initial = 0;
                _outside = _closing = false;
                _preview = OwnerForm._intervals;
                _numeric = _dragging = _overTime = _downTime = Field.None;
                _hover = _pressed = _editing = null;
                _feedback = null;
                Cursor = Cursors.Default;
                Prepare();
                Show();
                BringToFront();
                _elapsed.Restart();
                _animation.Start();
            }

            public void Dismiss()
            {
                if (!Visible || _closing)
                {
                    return;
                }

                if (!FinishNumber())
                {
                    return;
                }

                _dragging = _downTime = Field.None;
                Capture = false;
                _editing = _pressed = null;
                if (Focused)
                {
                    OwnerForm.ActiveControl = OwnerForm._statusLabel;
                }

                _closing = true;
                _initial = _amount;
                _elapsed.Restart();
                _animation.Start();
            }

            public void CancelEdit()
            {
                if (!Listening && _numeric == Field.None && _dragging == Field.None && _downTime == Field.None && _pressed == null)
                {
                    return;
                }

                _pressed = null;
                _editing = null;
                _numeric = _dragging = _downTime = Field.None;
                _preview = OwnerForm._intervals;
                _pressedButton = MouseButtons.None;
                Capture = false;
                _feedback = null;
                Redraw();
            }

            public void Accept(Keys key)
            {
                if (!Listening)
                {
                    return;
                }

                if ((key & Keys.KeyCode) == Keys.Escape)
                {
                    CancelEdit();
                    return;
                }

                if (HotkeyRules.Modifier(key & Keys.KeyCode))
                {
                    return;
                }

                _feedback = OwnerForm.Rebind(_editing, key);
                if (_feedback == null)
                {
                    _editing = null;
                }

                Redraw();
            }

            private void Edit(Binding item)
            {
                var form = OwnerForm;
                if (form._playbackTimer.Enabled)
                {
                    form.Pause();
                }

                form.Activate();
                Focus();
                if (!Focused)
                {
                    _feedback = "请先激活窗口，再重新绑定";
                    Redraw();
                    return;
                }

                _editing = item;
                _feedback = null;
                Redraw();
            }

            // At 120 fps the mail panel expands for ~16 frames, then settles over ~14.
            private float ScaleAt(float t)
            {
                float u = t - 1;
                return 1 + .12f * u * u * (2.5f * u + 1.5f);
            }

            private void Advance()
            {
                float t = Math.Min(1, (float)_elapsed.Elapsed.TotalMilliseconds / (_closing ? 115 : 250));
                _amount = _closing ? _initial * (1 - t) : t;
                if (t >= 1)
                {
                    _animation.Stop();
                    if (_closing)
                    {
                        Hide();
                        ReleaseFrames();
                        return;
                    }
                }

                Invalidate();
            }

            private static void Layer(Graphics g, Bitmap image, float opacity)
            {
                if (opacity <= 0)
                {
                    return;
                }

                if (opacity >= 1)
                {
                    g.DrawImageUnscaled(image, 0, 0);
                    return;
                }

                using (var attr = new ImageAttributes())
                {
                    attr.SetColorMatrix(new ColorMatrix { Matrix33 = opacity });
                    int x = image.Width / 10, y = image.Height / 40;
                    var bounds = new Rectangle(x, y, image.Width - 2 * x, image.Height - 2 * y);
                    g.DrawImage(image, bounds, x, y, bounds.Width, bounds.Height, GraphicsUnit.Pixel, attr);
                }
            }

            private Rectangle PanelRect()
            {
                float t = _closing ? _amount / Math.Max(.001f, _initial) : 1;
                float zoom = _closing ? ScaleAt(_initial) - .065f * (1 - t) * (1 - t) : ScaleAt(_amount);
                int dx = (int)Math.Round(Width * (zoom - 1) * .5f), dy = (int)Math.Round(Height * (zoom - 1) * .5f);
                return Rectangle.Inflate(ClientRectangle, dx, dy);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                if (_blurred == null)
                {
                    g.Clear(_brown);
                    return;
                }

                if (_panel.Size != ClientSize)
                {
                    _panel.Dispose();
                    _panel = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
                    _dirty = true;
                }

                var bounds = PanelRect();
                if (_dirty || _panelBounds != bounds)
                {
                    PaintPanel(bounds);
                }

                float t = _closing ? _amount / Math.Max(.001f, _initial) : 1;
                float alpha = _closing ? Math.Min(1, _initial * 6) * t : Math.Min(1, _amount * 6);
                // Keep the underlying text soft until the panel is gone. Hiding restores live progress.
                if (_blurred.Size == ClientSize)
                {
                    g.DrawImageUnscaled(_blurred, 0, 0);
                }
                else
                {
                    g.DrawImage(_blurred, ClientRectangle);
                }

                Layer(g, _panel, alpha);
                float hint = _closing ? Math.Min(1, Math.Max(0, _initial * 5 - 1)) * t * t : Math.Min(1, Math.Max(0, _amount * 5 - 1));
                if (hint > 0)
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.ScaleTransform(Width / 400f, Height / 250f);
                    DrawHint(g, hint);
                }
            }
        }
    }
}
