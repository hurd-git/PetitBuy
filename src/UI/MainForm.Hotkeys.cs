using System;
using System.Windows.Forms;

namespace PetitBuy
{
    internal sealed partial class MainForm
    {
        private const int StopId = 8, PlayId = 9, NoRepeat = 0x4000;
        private class Binding
        {
            public readonly Keys Default;
            public Keys Key;
            public int Id;
            public bool Bound;

            public Binding(int id, Keys key)
            {
                Id = id;
                Key = Default = key;
            }
        }

        private readonly Binding _stopKey = new Binding(StopId, Keys.F8), _playKey = new Binding(PlayId, Keys.F9);
        private Intervals _intervals;

        private bool SaveIntervals(Intervals next)
        {
            if (next.Message == _intervals.Message && next.Enter == _intervals.Enter)
            {
                return true;
            }

            if (!SettingsStore.Save(_stopKey.Key, _playKey.Key, next, _theme))
            {
                return false;
            }

            _intervals = next;
            return true;
        }

        private bool Register(int id, Keys key)
        {
            int modifiers = NoRepeat;
            if ((key & Keys.Alt) != 0)
            {
                modifiers |= 1;
            }

            if ((key & Keys.Control) != 0)
            {
                modifiers |= 2;
            }

            if ((key & Keys.Shift) != 0)
            {
                modifiers |= 4;
            }

            return _desktop.Register(Handle, id, modifiers, key & Keys.KeyCode);
        }

        // Reserve the new key before releasing the old binding.
        private int ReserveKey(Keys key)
        {
            int id = StopId;
            while (id == _stopKey.Id || id == _playKey.Id)
            {
                id++;
            }

            return Register(id, key) ? id : -1;
        }

        private string Rebind(Binding binding, Keys key)
        {
            if (!HotkeyRules.Allowed(key))
            {
                return "此键不可用，请换一个按键";
            }

            Binding other = binding == _stopKey ? _playKey : _stopKey;
            if (key == other.Key)
            {
                return "两个操作不能使用同一快捷键";
            }

            if (key == binding.Key && binding.Bound)
            {
                return null;
            }

            int next = ReserveKey(key);
            if (next < 0)
            {
                return "按键已被占用或系统保留，请换一个";
            }

            bool saved = SettingsStore.Save(binding == _stopKey ? key : _stopKey.Key, binding == _playKey ? key : _playKey.Key, _intervals, _theme);
            if (!saved)
            {
                _desktop.Unregister(Handle, next);
                return "保存失败，请检查目录写入权限";
            }

            if (binding.Bound)
            {
                _desktop.Unregister(Handle, binding.Id);
            }

            binding.Id = next;
            binding.Key = key;
            binding.Bound = true;
            if (!_session.Active && _session.Index == 0)
            {
                _statusLabel.Text = _stopKey.Bound && _playKey.Bound ? "共 " + _session.Document.Messages.Length + " 段" : "快捷键未绑定 · 点击设置修改";
            }

            return null;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            _stopKey.Bound = Register(_stopKey.Id, _stopKey.Key);
            _playKey.Bound = Register(_playKey.Id, _playKey.Key);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (_stopKey.Bound)
            {
                _desktop.Unregister(Handle, _stopKey.Id);
            }

            if (_playKey.Bound)
            {
                _desktop.Unregister(Handle, _playKey.Id);
            }

            _stopKey.Bound = _playKey.Bound = false;
            base.OnHandleDestroyed(e);
        }

        private void RunShortcut(int id)
        {
            var action = id == _stopKey.Id ? _stopKey : id == _playKey.Id ? _playKey : null;
            if (action == null || !action.Bound)
            {
                return;
            }

            if (_settingsPanel.NumberKey(action.Key))
            {
                return;
            }

            if (_settingsPanel.Listening)
            {
                _settingsPanel.Accept(action.Key);
                return;
            }

            if (action == _stopKey && _stopButton.Enabled)
            {
                StopAndReset();
            }

            if (action == _playKey && _playButton.Enabled && !_seeking)
            {
                HandlePlayRequest();
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (_settingsPanel.NumberKey(keyData))
            {
                return true;
            }

            if (_settingsPanel.Listening)
            {
                if ((msg.LParam.ToInt64() & 0x40000000) == 0)
                {
                    _settingsPanel.Accept(keyData);
                }

                return true;
            }

            if (keyData == Keys.Escape && _settingsPanel.Visible)
            {
                _settingsPanel.Dismiss();
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
