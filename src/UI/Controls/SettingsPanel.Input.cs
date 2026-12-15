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
            private const float RowLeft = 63, RowWidth = 274, MessageY = 68, StopY = 136, PlayY = 176;
            private const float TimeHeight = 36, KeyHeight = 34;
            private const float TrackLeft = 139, TrackRight = 255, CapWidth = 59, ValueLeft = 326 - CapWidth, CapCenter = ValueLeft + CapWidth / 2;
            private bool _numeric, _dragging, _overTime, _downTime;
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
                if (InRow(pt, StopY, KeyHeight))
                {
                    return OwnerForm._stopKey;
                }

                if (InRow(pt, PlayY, KeyHeight))
                {
                    return OwnerForm._playKey;
                }

                return null;
            }

            private static bool TimeHit(PointF pt)
            {
                return InRow(pt, MessageY, TimeHeight);
            }

            // The right button restores only the row on which it was pressed and released.
            private void RestoreRow(Binding binding)
            {
                var form = OwnerForm;
                _editing = null;
                _numeric = false;
                _feedback = null;
                if (binding != null)
                {
                    form.Rebind(binding, binding.Default);
                }
                else
                {
                    form.SaveIntervals(Intervals.Defaults);
                }

                _preview = form._intervals;
                Redraw();
            }

            private bool Commit(Intervals next)
            {
                bool ok = OwnerForm.SaveIntervals(next);
                _feedback = ok ? null : "保存失败，请检查目录写入权限";
                _preview = OwnerForm._intervals;
                Redraw();
                return ok;
            }

            private void BeginNumber()
            {
                var form = OwnerForm;
                form.Activate();
                Focus();
                if (!Focused)
                {
                    _feedback = "请先激活窗口，再修改间隔";
                    Redraw();
                    return;
                }

                _numeric = true;
                _digits = _preview.Message.ToString();
                _fresh = true;
                _feedback = null;
                Redraw();
            }

            private bool FinishNumber()
            {
                if (!_numeric)
                {
                    return true;
                }

                int value;
                _numeric = false;
                if (!int.TryParse(_digits, out value))
                {
                    _preview = OwnerForm._intervals;
                    Redraw();
                    return true;
                }

                return Commit(new Intervals(value));
            }

            public bool NumberKey(Keys key)
            {
                if (!_numeric)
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
                        n = _preview.Message;
                    }

                    _digits = Math.Min(Intervals.MaxMessage, Math.Max(Intervals.MinMessage, n + (code == Keys.Up ? 1 : -1))).ToString();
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
                _preview = int.TryParse(_digits, out value) ? new Intervals(value) : OwnerForm._intervals;
                _fresh = false;
                Redraw();
                return true;
            }

            private void DragValue(float x)
            {
                float t = Math.Max(0, Math.Min(1, (x - TrackLeft) / (TrackRight - TrackLeft)));
                int lo = Intervals.MinMessage, hi = Intervals.MaxMessage;
                int next = t >= 1 ? hi : lo + 10 * (int)Math.Round(t * (hi - lo) / 10f);
                if (next == _preview.Message)
                {
                    return;
                }

                _preview = new Intervals(next);
                _dirty = true;
                AnimateRows();
            }

            private void SetHover(Binding item, bool overTime)
            {
                if (_hover == item && overTime == _overTime)
                {
                    return;
                }

                _hover = item;
                _overTime = overTime;
                Cursor = item == null && !overTime ? Cursors.Default : LinkCursor;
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
                if (_dragging)
                {
                    DragValue(pt.X);
                    return;
                }

                SetHover(Hit(pt), TimeHit(pt));
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                SetHover(null, false);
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

                if (_downTime && e.Button == MouseButtons.Left)
                {
                    _editing = null;
                    _feedback = null;
                    if (pt.X >= TrackLeft - 9 && pt.X <= TrackRight + 10)
                    {
                        _overTime = _dragging = _downTime;
                        Capture = true;
                        DragValue(pt.X);
                    }
                }

                if (_pressed != null || _downTime)
                {
                    Redraw();
                }
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (e.Button != _pressedButton)
                {
                    return;
                }

                var item = _pressed;
                _pressed = null;
                _pressedButton = MouseButtons.None;
                var pt = Logical(e.Location);
                if (e.Button == MouseButtons.Right)
                {
                    if ((item != null && item == Hit(pt)) || (_downTime && TimeHit(pt)))
                    {
                        RestoreRow(item);
                    }
                    else
                    {
                        Redraw();
                    }
                }
                else if (_dragging)
                {
                    DragValue(pt.X);
                    _dragging = false;
                    Capture = false;
                    Commit(_preview);
                    SetHover(Hit(pt), TimeHit(pt));
                }
                else if (_downTime && TimeHit(pt))
                {
                    if (e.Button == MouseButtons.Left)
                    {
                        BeginNumber();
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
                        if (!path.IsVisible(pt) && Dismiss())
                        {
                            return;
                        }
                    }
                }

                _downTime = false;
                _outside = false;
                SetHover(Hit(pt), TimeHit(pt));
                AnimateRows();
            }
        }
    }
}
