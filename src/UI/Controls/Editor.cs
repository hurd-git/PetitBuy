using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PetitBuy
{
    internal sealed partial class MainForm
    {
        private sealed partial class Editor : TextBox
        {
            // Keep the native EDIT control's font metrics, IME and caret placement.
            [DllImport("gdi32.dll", EntryPoint = "GetObjectW", ExactSpelling = true)]
            private static extern int ReadFont(IntPtr font, int size, [Out] byte[] data);
            [DllImport("gdi32.dll", EntryPoint = "CreateFontIndirectW", ExactSpelling = true)]
            private static extern IntPtr MakeFont(byte[] data);
            [DllImport("gdi32.dll")]
            private static extern bool DeleteObject(IntPtr obj);
            private IntPtr _ownedFont;

            private void AssignFont(ref Message m)
            {
                var lf = new byte[92]; // LOGFONTW
                IntPtr next = IntPtr.Zero;
                if (ReadFont(m.WParam, lf.Length, lf) == lf.Length)
                {
                    lf[26] = 4; // lfQuality = ANTIALIASED_QUALITY
                    next = MakeFont(lf);
                }

                if (next != IntPtr.Zero)
                {
                    m.WParam = next;
                }

                IntPtr old = _ownedFont;
                base.WndProc(ref m);
                _ownedFont = next;
                if (old != IntPtr.Zero)
                {
                    DeleteObject(old);
                }
            }

            protected override void OnHandleDestroyed(EventArgs e)
            {
                base.OnHandleDestroyed(e);
                if (_ownedFont != IntPtr.Zero)
                {
                    DeleteObject(_ownedFont);
                    _ownedFont = IntPtr.Zero;
                }
            }

            [DllImport("user32.dll")]
            private static extern bool HideCaret(IntPtr hwnd);
            [DllImport("user32.dll")]
            private static extern bool GetCaretPos(out Point pt);
            [DllImport("user32.dll")]
            private static extern uint GetCaretBlinkTime();
            private readonly Timer _blink = new Timer();
            private bool _lit, _composing;
            private Rectangle _lastCaret;
            private readonly IDesktop _desktop;

            public Editor(IDesktop desktop)
            {
                _desktop = desktop;
                AcceptedText = string.Empty;
                _blink.Tick += delegate
                {
                    _lit = !_lit;
                    RefreshCaret();
                };
            }

            private void RefreshCaret()
            {
                if (!_lastCaret.IsEmpty)
                {
                    Invalidate(_lastCaret);
                }

                _lastCaret = Rectangle.Empty;
                Point pos;
                if (!_lit || !Focused || ReadOnly || _composing || SelectionLength != 0 || !GetCaretPos(out pos))
                {
                    return;
                }

                int height = RowHeight > 1 ? RowHeight : Font.Height;
                int width = Math.Max(2, (int)Math.Round(height * 7.0 / 55));
                if (pos.X < 0 || pos.X > ClientSize.Width || pos.Y < 0 || pos.Y >= ClientSize.Height)
                {
                    return;
                }

                _lastCaret = new Rectangle(Math.Min(pos.X, Math.Max(0, ClientSize.Width - width)), pos.Y, width, height);
                Invalidate(_lastCaret);
            }

            private void RestartBlink()
            {
                _blink.Stop();
                _lit = Focused && !ReadOnly && !_composing;
                if (_lit && SelectionLength == 0)
                {
                    uint ms = GetCaretBlinkTime();
                    if (ms > 0 && ms < int.MaxValue)
                    {
                        _blink.Interval = (int)ms;
                        _blink.Start();
                    }
                }

                RefreshCaret();
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _blink.Stop();
                }

                base.Dispose(disposing);
                if (disposing)
                {
                    _blink.Dispose();
                }
            }

            public event Action ViewChanged;

            public void RedrawView()
            {
                if (ViewChanged != null)
                {
                    ViewChanged();
                }
            }

            public int RowHeight = 1;
            public PlaybackRail ScrollRail;
            private int _delta;

            private void Wheel(int amount)
            {
                _delta += amount;
                if (ScrollRail != null && Math.Abs(_delta) >= 120)
                {
                    ScrollRail.Scroll(-3 * (_delta / 120));
                }

                _delta %= 120;
            }

            // Clip even direct EDIT drawing (ScrollWindow / GetDC) behind an opaque sibling.
            // Only pass mouse input through to EDIT while editing is available.
            public class Display : Control
            {
                private readonly Editor _edit;

                public Display(Editor source)
                {
                    _edit = source;
                    TabStop = false;
                    SetStyle(ControlStyles.Selectable, false);
                    SetStyle(ControlStyles.UserPaint | ControlStyles.Opaque | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
                    _edit.ViewChanged += delegate
                    {
                        if (!IsDisposed)
                        {
                            Invalidate();
                        }
                    };
                    _edit.Invalidated += delegate
                    {
                        _edit.RedrawView();
                    };
                    _edit.SizeChanged += delegate
                    {
                        Bounds = _edit.Bounds;
                    };
                    _edit.LocationChanged += delegate
                    {
                        Bounds = _edit.Bounds;
                    };
                }

                protected override void WndProc(ref Message m)
                {
                    if (m.Msg == 0x84)
                    {
                        m.Result = (IntPtr)(_edit.ReadOnly ? 1 : -1);
                        return;
                    }

                    if (m.Msg == 0x20A)
                    {
                        _edit.Wheel(unchecked((short)(m.WParam.ToInt64() >> 16)));
                        return;
                    }

                    base.WndProc(ref m);
                }

                protected override void OnPaint(PaintEventArgs e)
                {
                    if (!_edit.IsDisposed && _edit.IsHandleCreated)
                    {
                        _edit.DrawFrame(e.Graphics);
                    }
                }
            }

            protected override CreateParams CreateParams
            {
                get
                {
                    var p = base.CreateParams;
                    p.Style |= 0x04000000;
                    return p;
                }
            }

            // Win32 messages observed by the native EDIT host. Keep numeric IDs at the boundary.
            private enum EditMessage
            {
                Resize = 5,
                SetFocus = 7,
                KillFocus = 8,
                SetText = 12,
                SetFont = 0x30,
                SetSelection = 0xB1,
                LineScroll = 0xB6,
                ScrollCaret = 0xB7,
                ReplaceSelection = 0xC2,
                EditUndo = 0xC7,
                SetReadOnly = 0xCF,
                KeyDown = 0x100,
                Character = 0x102,
                ImeStart = 0x10D,
                ImeEnd = 0x10E,
                ImeComposition = 0x10F,
                Timer = 0x113,
                HorizontalScroll = 0x114,
                VerticalScroll = 0x115,
                MouseMove = 0x200,
                LeftDown = 0x201,
                LeftUp = 0x202,
                DoubleClick = 0x203,
                MouseWheel = 0x20A,
                ImeSetContext = 0x281,
                Cut = 0x300,
                Paste = 0x302,
                Clear = 0x303,
                Undo = 0x304
            }

            protected override void WndProc(ref Message m)
            {
                var message = (EditMessage)m.Msg;
                if (message == EditMessage.SetFont)
                {
                    AssignFont(ref m);
                    return;
                }

                if (message == EditMessage.MouseWheel)
                {
                    Wheel(unchecked((short)(m.WParam.ToInt64() >> 16)));
                    return;
                }

                if (!ReadOnly && !_restoring)
                {
                    if (message == EditMessage.ImeSetContext && m.WParam != IntPtr.Zero)
                    {
                        // 只隐藏系统组词白框，候选列表仍由输入法自己定位和绘制。
                        m.LParam = (IntPtr)(m.LParam.ToInt64() & ~0x80000000L);
                    }

                    if (message == EditMessage.ImeComposition)
                    {
                        // 组词、候选变化和取消都不写入编辑器，也不生成临时选区。
                        if ((m.LParam.ToInt64() & ResultString) == 0)
                        {
                            return;
                        }

                        string result = ReadImeResult();
                        if (result.Length > 0)
                        {
                            CommitImeResult(result);
                            return;
                        }

                        // 未取得整词时交给原生控件处理逐字提交。
                    }

                    char ch = (char)(m.WParam.ToInt64() & 0xffff);
                    if (message == EditMessage.Paste || (message == EditMessage.Character && ch == 22))
                    {
                        PasteClipboard();
                        return;
                    }

                    if (!_editing && RejectDeletion(message, ch))
                    {
                        Warn();
                        return;
                    }

                    if (message == EditMessage.Character && (ch == '\r' || ch == '\n') && HandleBreak())
                    {
                        return;
                    }

                    if (message == EditMessage.Character && ch >= 32 && !CanInsert(ch.ToString()))
                    {
                        Warn();
                        return;
                    }
                }

                // A native replacement can notify once for deletion and again for insertion.
                // Validate only its final value, retaining the original selection on rejection.
                bool edit = !ReadOnly && !_restoring && !_editing && CanChangeText(message);
                if (edit)
                {
                    RememberSelection();
                    _editing = true;
                    _changed = false;
                    try
                    {
                        base.WndProc(ref m);
                    }
                    finally
                    {
                        _editing = false;
                    }

                    if (_changed)
                    {
                        OnTextChanged(EventArgs.Empty);
                    }
                }
                else
                {
                    base.WndProc(ref m);
                }

                UpdateEditorView(message);
            }

            private static bool CanChangeText(EditMessage message)
            {
                switch (message)
                {
                    case EditMessage.KeyDown:
                    case EditMessage.Character:
                    case EditMessage.ImeComposition:
                    case EditMessage.ReplaceSelection:
                    case EditMessage.Cut:
                    case EditMessage.Clear:
                    case EditMessage.Undo:
                    case EditMessage.EditUndo:
                        return true;
                    default:
                        return false;
                }
            }

            private void UpdateEditorView(EditMessage message)
            {
                if (message == EditMessage.SetFocus)
                {
                    HideCaret(Handle);
                    RestartBlink();
                }

                if (message == EditMessage.KillFocus)
                {
                    _blink.Stop();
                    _lit = _composing = false;
                    RefreshCaret();
                    Invalidate();
                    return;
                }

                bool clipboard = message >= EditMessage.Cut && message <= EditMessage.Undo;
                bool selection = message == EditMessage.LeftDown || message == EditMessage.LeftUp ||
                    message == EditMessage.SetSelection;
                bool dragging = Capture && message == EditMessage.MouseMove;
                bool scrolling = message == EditMessage.LineScroll || message == EditMessage.VerticalScroll;
                bool typing = message == EditMessage.KeyDown || message == EditMessage.Character;
                bool compositionEdge = message == EditMessage.ImeStart || message == EditMessage.ImeEnd;
                if (compositionEdge)
                {
                    _composing = message == EditMessage.ImeStart;
                }

                bool resetCaret = typing || selection || clipboard || message == EditMessage.ReplaceSelection ||
                    message == EditMessage.SetText || message == EditMessage.SetReadOnly || message == EditMessage.EditUndo;
                if (Focused && (resetCaret || compositionEdge))
                {
                    RestartBlink();
                }

                bool autoScroll = Capture && message == EditMessage.Timer;
                if (autoScroll || (Focused && (scrolling || dragging || message == EditMessage.Resize)))
                {
                    RefreshCaret();
                }

                if (typing || selection || dragging || scrolling || autoScroll || clipboard ||
                    message == EditMessage.ImeComposition || compositionEdge ||
                    message == EditMessage.HorizontalScroll || message == EditMessage.ScrollCaret ||
                    message == EditMessage.ReplaceSelection || message == EditMessage.SetFocus ||
                    message == EditMessage.DoubleClick)
                {
                    Invalidate();
                }
            }

            private bool KeepTrailingSpace(int end, int bodyEnd)
            {
                return Focused && GetLineFromCharIndex(end - 1) == GetLineFromCharIndex(Math.Max(0, bodyEnd - 1));
            }
        }
    }
}
