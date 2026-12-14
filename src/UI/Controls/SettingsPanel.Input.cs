using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PetitBuy
{
    internal sealed partial class MainForm
    {
        private sealed partial class SettingsPanel
        {
            private const float RowLeft = 63, RowWidth = 274, MessageY = 61, EnterY = 97, StopY = 149, PlayY = 182;
            private const float TrackLeft = 139, TrackRight = 255, CapWidth = 59, ValueLeft = 326 - CapWidth, CapCenter = ValueLeft + CapWidth / 2;
            private enum Field
            {
                None,
                Message,
                Enter
            }

            private Field _numeric, _dragging, _overTime, _downTime;
            private Intervals _preview;
            private string _digits;
            private bool _fresh;

            private static GraphicsPath Card()
            {
                var p = new GraphicsPath();
                p.AddBezier(200, 11, 142, 11, 102, 10, 74, 13);
                p.AddBezier(74, 13, 52, 15, 49, 25, 48, 48);
                p.AddBezier(48, 48, 47, 87, 47, 145, 48, 182);
                p.AddBezier(48, 182, 49, 206, 52, 215, 74, 217);
                p.AddBezier(74, 217, 126, 221, 274, 221, 326, 217);
                p.AddBezier(326, 217, 348, 215, 351, 206, 352, 182);
                p.AddBezier(352, 182, 353, 145, 353, 87, 352, 48);
                p.AddBezier(352, 48, 351, 25, 348, 15, 326, 13);
                p.AddBezier(326, 13, 298, 10, 258, 11, 200, 11);
                p.CloseFigure();
                return p;
            }

            // 用当前动画帧的矩形反算到 400 × 250 设计坐标，保证缩放过程中点击区域跟随画面。
            private PointF Logical(Point pt)
            {
                var r = PanelRect();
                return new PointF((pt.X - r.X) * 400f / r.Width, (pt.Y - r.Y) * 250f / r.Height);
            }

            private static bool InRow(PointF pt, float y, float h)
            {
                if (Math.Abs(pt.Y - y) > h / 2 || pt.X < RowLeft || pt.X > RowLeft + RowWidth)
                {
                    return false;
                }

                using (var row = Soft(RowLeft, y - h / 2, RowWidth, h, 12))
                {
                    return row.IsVisible(pt);
                }
            }

            private Binding Hit(PointF pt)
            {
                if (InRow(pt, StopY, 28))
                {
                    return OwnerForm._stopKey;
                }

                if (InRow(pt, PlayY, 28))
                {
                    return OwnerForm._playKey;
                }

                return null;
            }

            private static Field TimeHit(PointF pt)
            {
                return InRow(pt, MessageY, 31) ? Field.Message : InRow(pt, EnterY, 31) ? Field.Enter : Field.None;
            }

            // The right button restores only the row on which it was pressed and released.
            private void RestoreRow(Field field, Binding binding)
            {
                var form = OwnerForm;
                if (form._playbackTimer.Enabled)
                {
                    form.Pause();
                }

                _editing = null;
                _numeric = Field.None;
                _feedback = null;
                if (binding != null)
                {
                    form.Rebind(binding, binding.Default);
                }
                else
                {
                    bool message = field == Field.Message;
                    int value = message ? Intervals.Defaults.Message : Intervals.Defaults.Enter;
                    form.SaveIntervals(form._intervals.With(message, value));
                }

                _preview = form._intervals;
                Redraw();
            }

            private static int Minimum(Field field)
            {
                return field == Field.Message ? Intervals.MinMessage : Intervals.MinEnter;
            }

            private int Maximum(Field field)
            {
                return field == Field.Message ? Intervals.MaxMessage : _preview.MaxEnter;
            }

            private int Value(Field field)
            {
                return field == Field.Message ? _preview.Message : _preview.Enter;
            }

            private bool Commit(Intervals next)
            {
                bool ok = OwnerForm.SaveIntervals(next);
                _feedback = ok ? null : "保存失败，请检查目录写入权限";
                _preview = OwnerForm._intervals;
                Redraw();
                return ok;
            }

            private void BeginNumber(Field field)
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
                    _feedback = "请先激活窗口，再修改间隔";
                    Redraw();
                    return;
                }

                _numeric = field;
                _digits = Value(field).ToString();
                _fresh = true;
                _feedback = null;
                Redraw();
            }

            private bool FinishNumber()
            {
                if (_numeric == Field.None)
                {
                    return true;
                }

                int value;
                var field = _numeric;
                _numeric = Field.None;
                if (!int.TryParse(_digits, out value))
                {
                    _preview = OwnerForm._intervals;
                    Redraw();
                    return true;
                }

                return Commit(OwnerForm._intervals.With(field == Field.Message, value));
            }

            public bool NumberKey(Keys key)
            {
                if (_numeric == Field.None)
                {
                    return false;
                }

                var code = key & Keys.KeyCode;
                if (code == Keys.Escape)
                {
                    CancelEdit();
                    return true;
                }

                if (code == Keys.Enter || code == Keys.Tab)
                {
                    FinishNumber();
                    return true;
                }

                if (key == (Keys.Control | Keys.A))
                {
                    _fresh = true;
                    Redraw();
                    return true;
                }

                if (code == Keys.Back || code == Keys.Delete)
                {
                    _digits = _fresh || code == Keys.Delete || _digits.Length == 0 ? "" : _digits.Substring(0, _digits.Length - 1);
                }
                else if (code == Keys.Up || code == Keys.Down)
                {
                    int n;
                    if (!int.TryParse(_digits, out n))
                    {
                        n = Value(_numeric);
                    }

                    _digits = Math.Min(Maximum(_numeric), Math.Max(Minimum(_numeric), n + (code == Keys.Up ? 1 : -1))).ToString();
                }
                else
                {
                    int digit = code >= Keys.D0 && code <= Keys.D9 ? code - Keys.D0 : code >= Keys.NumPad0 && code <= Keys.NumPad9 ? code - Keys.NumPad0 : -1;
                    if (digit < 0 || (key & Keys.Modifiers) != 0)
                    {
                        return false;
                    }

                    if (_fresh)
                    {
                        _digits = "";
                    }

                    if (_digits.Length < 4)
                    {
                        _digits += digit;
                    }
                }

                int value;
                _preview = int.TryParse(_digits, out value) ? OwnerForm._intervals.With(_numeric == Field.Message, value) : OwnerForm._intervals;
                _fresh = false;
                Redraw();
                return true;
            }

            private void DragValue(float x)
            {
                float t = Math.Max(0, Math.Min(1, (x - TrackLeft) / (TrackRight - TrackLeft)));
                int lo = Minimum(_dragging), hi = Maximum(_dragging);
                int next = t >= 1 ? hi : lo + 10 * (int)Math.Round(t * (hi - lo) / 10f);
                // Base each preview on the saved pair so dragging back restores the Enter delay.
                _preview = OwnerForm._intervals.With(_dragging == Field.Message, next);
                _dirty = true;
                AnimateRows();
            }

            private void SetHover(Binding item, Field field)
            {
                if (_hover == item && field == _overTime)
                {
                    return;
                }

                _hover = item;
                _overTime = field;
                Cursor = item == null && field == Field.None ? Cursors.Default : LinkCursor;
                AnimateRows();
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (_closing)
                {
                    return;
                }

                var pt = Logical(e.Location);
                if (_dragging != Field.None)
                {
                    DragValue(pt.X);
                    return;
                }

                SetHover(Hit(pt), TimeHit(pt));
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                SetHover(null, Field.None);
            }

            private MouseButtons _pressedButton;

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (_closing)
                {
                    return;
                }

                var pt = Logical(e.Location);
                if (e.Button == MouseButtons.Left && !FinishNumber())
                {
                    return;
                }

                _pressedButton = e.Button;
                _pressed = Hit(pt);
                _downTime = TimeHit(pt);
                using (var path = Card())
                {
                    _outside = !path.IsVisible(pt);
                }

                if (_downTime != Field.None && e.Button == MouseButtons.Left)
                {
                    _editing = null;
                    _feedback = null;
                    if (pt.X >= TrackLeft - 9 && pt.X <= TrackRight + 10)
                    {
                        if (OwnerForm._playbackTimer.Enabled)
                        {
                            OwnerForm.Pause();
                        }

                        _overTime = _dragging = _downTime;
                        Capture = true;
                        DragValue(pt.X);
                    }
                }

                if (_pressed != null || _downTime != Field.None)
                {
                    Redraw();
                }
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (_closing || e.Button != _pressedButton)
                {
                    return;
                }

                var item = _pressed;
                _pressed = null;
                _pressedButton = MouseButtons.None;
                var pt = Logical(e.Location);
                if (e.Button == MouseButtons.Right)
                {
                    if ((item != null && item == Hit(pt)) || (_downTime != Field.None && _downTime == TimeHit(pt)))
                    {
                        RestoreRow(_downTime, item);
                    }
                    else
                    {
                        Redraw();
                    }
                }
                else if (_dragging != Field.None)
                {
                    DragValue(pt.X);
                    _dragging = Field.None;
                    Capture = false;
                    Commit(_preview);
                    SetHover(Hit(pt), TimeHit(pt));
                }
                else if (_downTime != Field.None && _downTime == TimeHit(pt))
                {
                    if (e.Button == MouseButtons.Left)
                    {
                        BeginNumber(_downTime);
                    }
                }
                else if (item != null)
                {
                    if (item == Hit(pt) && e.Button == MouseButtons.Left)
                    {
                        Edit(item);
                    }
                    else
                    {
                        Redraw();
                    }
                }
                else if (_outside && e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location))
                {
                    using (var path = Card())
                    {
                        if (!path.IsVisible(pt))
                        {
                            Dismiss();
                        }
                    }
                }

                _downTime = Field.None;
                _outside = false;
                if (!_closing)
                {
                    SetHover(Hit(pt), TimeHit(pt));
                    AnimateRows();
                }
            }
        }
    }
}
