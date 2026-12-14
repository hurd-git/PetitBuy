using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PetitBuy
{
    internal sealed partial class MainForm
    {
        private sealed partial class Editor
        {
            [DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = CharSet.Unicode)]
            private static extern IntPtr ReplaceSelection(IntPtr hwnd, int message, IntPtr undo, string value);
            [DllImport("imm32.dll")]
            private static extern IntPtr ImmGetContext(IntPtr window);
            [DllImport("imm32.dll")]
            private static extern bool ImmReleaseContext(IntPtr window, IntPtr context);
            [DllImport("imm32.dll", ExactSpelling = true)]
            private static extern int ImmGetCompositionStringW(IntPtr context, int index, [Out] byte[] buffer, int length);
            public event Action LimitReached;
            public string AcceptedText { get; private set; }

            private bool _restoring, _editing, _changed;
            private int _beforeStart, _beforeLength;

            private void Warn()
            {
                if (LimitReached != null)
                {
                    LimitReached();
                }
            }

            private void RememberSelection()
            {
                _beforeStart = SelectionStart;
                _beforeLength = SelectionLength;
            }

            // Check the paragraph being changed, including the unselected suffix.
            private string EditedBlock(string insert, out int start, out int end, out int caret)
            {
                string value = Text;
                int a = SelectionStart, b = a + SelectionLength;
                start = a > 0 ? value.LastIndexOf('\n', a - 1) + 1 : 0;
                end = value.IndexOf('\r', b);
                if (end < 0)
                {
                    end = value.Length;
                }

                caret = a - start + insert.Length;
                return value.Substring(start, a - start) + insert + value.Substring(b, end - b);
            }

            private bool CanInsert(string insert)
            {
                int start, end, caret;
                return MessageRules.Fits(EditedBlock(insert, out start, out end, out caret));
            }

            private bool HandleBreak()
            {
                string value = Text;
                int pos = SelectionStart;
                // Count real paragraph boundaries, not lines created by word wrapping.
                int start = pos > 0 ? value.LastIndexOf('\n', pos - 1) + 1 : 0;
                if (pos == start || string.IsNullOrWhiteSpace(value.Substring(start, pos - start)))
                {
                    return true;
                }

                int end = pos + SelectionLength;
                // At the end of a paragraph an existing draft already occupies the gap.
                int next = value.IndexOf('\n', end);
                if (next < 0 || !string.IsNullOrWhiteSpace(value.Substring(end, next - end)))
                {
                    return false;
                }

                int following = value.IndexOf('\n', next + 1);
                if (following < 0)
                {
                    following = value.Length;
                }

                if (!string.IsNullOrWhiteSpace(value.Substring(next + 1, following - next - 1)))
                {
                    return false;
                }

                if (SelectionLength == 0)
                {
                    Select(next + 1, 0);
                    ScrollToCaret();
                }

                return true;
            }

            // Leave unchanged paragraphs in the native editor, including their scroll position.
            private void ReplaceChangedRows(string oldValue, string newValue, bool undo)
            {
                int start = 0, shared = 0;
                int limit = Math.Min(oldValue.Length, newValue.Length);
                while (shared < limit && oldValue[shared] == newValue[shared])
                {
                    if (oldValue[shared] == '\n')
                    {
                        start = shared + 1;
                    }

                    shared++;
                }

                int tail = 0;
                for (int k = 1; k <= limit - start; k++)
                {
                    char c = oldValue[oldValue.Length - k];
                    if (c != newValue[newValue.Length - k])
                    {
                        break;
                    }

                    if (c == '\r')
                    {
                        tail = k;
                    }
                }

                Select(start, oldValue.Length - start - tail);
                ReplaceSelection(Handle, 0xC2, undo ? (IntPtr)1 : IntPtr.Zero, newValue.Substring(start, newValue.Length - start - tail));
            }

            private string CommittedText()
            {
                IntPtr context = ImmGetContext(Handle);
                if (context == IntPtr.Zero)
                {
                    return "";
                }

                try
                {
                    int len = ImmGetCompositionStringW(context, 0x800, null, 0);
                    if (len <= 0)
                    {
                        return "";
                    }

                    var bytes = new byte[len];
                    int count = ImmGetCompositionStringW(context, 0x800, bytes, len);
                    return count <= 0 ? "" : System.Text.Encoding.Unicode.GetString(bytes, 0, count);
                }
                finally
                {
                    ImmReleaseContext(Handle, context);
                }
            }

            // 选区两端未被替换的文字也占用段落容量。先拼出受影响的整段，再分句和映射光标。
            // 键入、输入法提交和删除换行统一走长度校验，不能复用这里的自动分句。
            public void PasteText(string insert)
            {
                if (ReadOnly || string.IsNullOrEmpty(insert))
                {
                    return;
                }

                insert = insert.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n");
                int start, end, caret;
                string raw = EditedBlock(insert, out start, out end, out caret);
                string block = MessageRules.CleanParagraphs(raw, ref caret);
                if (!MessageRules.Fits(block))
                {
                    block = MessageRules.WrapImport(block, ref caret);
                }

                string value = Text;
                caret += start;
                // Include both neighbours when collapsing pasted blanks. Replace once for Undo.
                string next = value.Substring(0, start) + block + value.Substring(end);
                string compact = MessageRules.CleanParagraphs(next, ref caret);
                if (compact != next)
                {
                    if (compact == value)
                    {
                        return;
                    }

                    ReplaceChangedRows(value, compact, true);
                }
                else if (block != raw)
                {
                    Select(start, end - start);
                    ReplaceSelection(Handle, 0xC2, (IntPtr)1, block);
                }
                else
                {
                    ReplaceSelection(Handle, 0xC2, (IntPtr)1, insert);
                    return;
                }

                Select(caret, 0);
                ScrollToCaret();
            }

            private void PasteClipboard()
            {
                if (ReadOnly)
                {
                    return;
                }

                try
                {
                    PasteText(_desktop.ReadClipboard());
                }
                catch (ExternalException)
                {
                    System.Media.SystemSounds.Beep.Play();
                }
            }

            protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
            {
                if (keyData == (Keys.Control | Keys.V) || keyData == (Keys.Shift | Keys.Insert))
                {
                    PasteClipboard();
                    return true;
                }

                return base.ProcessCmdKey(ref msg, keyData);
            }

            protected override void OnTextChanged(EventArgs e)
            {
                if (_restoring)
                {
                    return;
                }

                if (_editing)
                {
                    _changed = true;
                    return;
                }

                string value = Text;
                // Also guard native changes such as deleting a paragraph break or an IME replacement.
                if (!MessageRules.Fits(value))
                {
                    _restoring = true;
                    try
                    {
                        Text = AcceptedText;
                        Select(Math.Min(_beforeStart, TextLength), Math.Min(_beforeLength, Math.Max(0, TextLength - _beforeStart)));
                        ScrollToCaret();
                    }
                    finally
                    {
                        _restoring = false;
                    }

                    Warn();
                    return;
                }

                // Deleting the last word between two blanks can also create a blank run.
                int caret = SelectionStart;
                string compact = MessageRules.CleanParagraphs(value, ref caret, KeepTrailingSpace);
                if (compact != value)
                {
                    _restoring = true;
                    try
                    {
                        ReplaceChangedRows(value, compact, false);
                        Select(caret, 0);
                        ScrollToCaret();
                    }
                    finally
                    {
                        _restoring = false;
                    }
                }

                AcceptedText = compact;
                base.OnTextChanged(e);
            }
        }
    }
}
