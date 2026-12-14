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
            private Bitmap _backdrop, _blurred, _panel, _hint;
            private PanelScaler _scaler;
            private bool _outside, _closing;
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

            private const int CloseMs = 60;
            private float _amount, _exit;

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
                if (_backdrop != null)
                {
                    _backdrop.Dispose();
                    _backdrop = null;
                }

                ReleasePanel();
            }

            private void ReleasePanel()
            {
                if (_blurred != null)
                {
                    _blurred.Dispose();
                    _blurred = null;
                }

                if (_hint != null)
                {
                    _hint.Dispose();
                    _hint = null;
                }

                if (_scaler != null)
                {
                    _scaler.Dispose();
                    _scaler = null;
                }

                if (_panel != null)
                {
                    _panel.Dispose();
                    _panel = null;
                }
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

            // 在暂停后截取一次背景，面板动画期间复用模糊图。
            private void Prepare()
            {
                ReleaseFrames();
                var form = (MainForm)Parent;
                using (var sharp = form.Snapshot())
                using (var mid = Resample(sharp, 168, 105))
                {
                    _backdrop = Resample(mid, 96, 60);
                }

                using (var g = Graphics.FromImage(_backdrop))
                using (var b = new SolidBrush(Color.FromArgb(_theme == 0 ? 111 : 96, 18, 17, 15)))
                {
                    g.FillRectangle(b, 0, 0, _backdrop.Width, _backdrop.Height);
                }

                PreparePanel();
                Redraw();
            }

            // 跨显示器时只重建与尺寸有关的缓存，保留当前进度、滑块和输入状态。
            private void PreparePanel()
            {
                ReleasePanel();
                _blurred = Resample(_backdrop, Width, Height);
                _panel = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
                _dirty = true;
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
                if (_panel == null)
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

            // 按静止时的物理像素排版一次。每帧重绘不同字号会让小字的笔画和字距来回跳动。
            private void PaintPanel()
            {
                using (var g = Graphics.FromImage(_panel))
                {
                    g.Clear(Color.Transparent);
                    g.ScaleTransform(Width / 400f, Height / 250f);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    DrawPanel(g, OwnerForm);
                }

                _dirty = false;
            }

            public void OpenPanel()
            {
                if (Visible)
                {
                    return;
                }

                // 齿轮不抢前台，不能只依赖窗体激活事件。先暂停再拍摄模糊背景。
                OwnerForm.Pause();
                _amount = _exit = 0;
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

            public bool Dismiss()
            {
                if (!Visible || _closing)
                {
                    return true;
                }

                if (!FinishNumber())
                {
                    return false;
                }

                _dragging = _downTime = Field.None;
                Capture = false;
                _editing = _pressed = null;
                if (Focused)
                {
                    OwnerForm.ActiveControl = OwnerForm._statusLabel;
                }

                // 冻结当前展开进度，从松开时的尺寸和透明度直接收尾。
                _closing = true;
                _rowMotion.Stop();
                _pressedButton = MouseButtons.None;
                _outside = false;
                _elapsed.Restart();
                _animation.Start();
                return true;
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

                _feedback = OwnerForm.Rebind(_editing, key == Keys.Delete ? Keys.None : key);
                if (_feedback == null)
                {
                    _editing = null;
                }

                Redraw();
            }

            private void Edit(Binding item)
            {
                var form = OwnerForm;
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
                float elapsed = (float)_elapsed.Elapsed.TotalMilliseconds;
                if (_closing)
                {
                    if (elapsed >= CloseMs)
                    {
                        _animation.Stop();
                        Hide();
                        ReleaseFrames();
                        return;
                    }

                    float t = elapsed / CloseMs;
                    _exit = t * (2 - t);
                }
                else
                {
                    _amount = Math.Min(1, elapsed / 250);
                    if (_amount >= 1)
                    {
                        _animation.Stop();
                    }
                }

                Invalidate();
            }

            private void Layer(Graphics g, RectangleF bounds, float opacity)
            {
                if (opacity <= 0)
                {
                    return;
                }

                if (opacity >= 1 && bounds.Width == Width && bounds.Height == Height)
                {
                    g.DrawImageUnscaled(_panel, 0, 0);
                    return;
                }

                if (_scaler == null)
                {
                    _scaler = new PanelScaler(_panel.Size);
                }

                _scaler.Draw(g, _panel, bounds, opacity);
            }

            private RectangleF PanelRect()
            {
                float zoom = ScaleAt(_amount) * (1 - .015f * _exit);
                return new RectangleF(Width * (1 - zoom) * .5f, Height * (1 - zoom) * .5f, Width * zoom, Height * zoom);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                if (_backdrop == null)
                {
                    g.Clear(_brown);
                    return;
                }

                if (_panel.Size != ClientSize)
                {
                    PreparePanel();
                }

                if (_dirty)
                {
                    PaintPanel();
                }

                // 背景已经不透明，直接复制，省去整窗逐像素混合。
                var mode = g.CompositingMode;
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImageUnscaled(_blurred, 0, 0);
                g.CompositingMode = mode;

                Layer(g, PanelRect(), Math.Min(1, _amount * 6) * (1 - _exit));
                float hint = Math.Min(1, Math.Max(0, _amount * 5 - 1)) * (1 - _exit);
                if (hint > 0)
                {
                    DrawHint(g, hint);
                }
            }
        }
    }
}
