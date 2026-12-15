using System;
using System.Drawing;
using System.Windows.Forms;

namespace PetitBuy
{
    internal sealed partial class MainForm
    {
        private readonly Timer _playbackTimer = new Timer
        {
            Interval = 10
        };
        private bool _seeking;

        private void HandlePlayRequest(bool fromShortcut = false)
        {
            if (!_settingsPanel.Dismiss())
            {
                return;
            }

            try
            {
                TogglePlayback(fromShortcut);
            }
            catch (Exception ex)
            {
                Pause(ex.Message);
            }
        }

        private void UpdatePlaybackControls()
        {
            _playButton.SetPlaying(_playbackTimer.Enabled);
            _playButton.AccessibleName = _playbackTimer.Enabled ? "暂停" : _session.Paused ? "继续" : "播放";
            _stopButton.Enabled = _session.Active;
            _playButton.Enabled = _session.Document.Messages.Length > 0;
            if (_session.Active && !_editor.ReadOnly)
            {
                LeaveEditor();
                _scrollRail.BeginFollow();
            }

            _editor.ReadOnly = _session.Active;
            _editor.Enabled = !_session.Active;
            Invalidate(true);
        }

        private void TogglePlayback(bool fromShortcut = false)
        {
            if (_session.Active && !_session.Paused)
            {
                Pause();
                return;
            }

            if (!_session.Active)
            {
                LeaveEditor();
                if (_session.Document.Messages.Length == 0)
                {
                    return;
                }

                _editor.Select(0, 0);
            }

            _limitTimer.Stop();
            _limitMotion.Stop();
            _session.Start(fromShortcut);
            SyncPlaybackView(true);
        }

        private void Pause(string reason = null)
        {
            if (!_session.Active || _session.Paused)
            {
                return;
            }

            _playbackTimer.Stop();
            int previousIndex = _session.Index;
            _session.Pause(reason);
            SyncPlaybackView(previousIndex != _session.Index);
        }

        private void StopAndReset()
        {
            _settingsPanel.Dismiss();
            _seeking = false;
            if (Capture)
            {
                Capture = false;
            }

            _playbackTimer.Stop();
            _session.Reset();
            SyncPlaybackView(false);
        }

        private void End(string reason)
        {
            _playbackTimer.Stop();
            _session.End(reason);
            SyncPlaybackView(false);
        }

        private void SyncPlaybackView(bool follow)
        {
            _statusLabel.Text = _session.Status;
            _playbackTimer.Enabled = _session.Active && !_session.Paused;
            UpdatePlaybackControls();
            if (!_session.Active)
            {
                _scrollRail.EndFollow(_session.Index == 0);
            }
            else if (follow)
            {
                ShowPosition(!_session.Paused);
            }
        }

        private void Tick()
        {
            if (!_playbackTimer.Enabled)
            {
                return;
            }

            var previousMode = _session.Mode;
            int previousIndex = _session.Index;
            string previousStatus = _session.Status;
            _session.Tick(Handle, _intervals);
            if (!_session.Active || _session.Paused)
            {
                SyncPlaybackView(previousIndex != _session.Index);
                return;
            }

            if (previousMode != _session.Mode)
            {
                Invalidate(new Rectangle(0, Height - (int)(48 * UiScale), (int)(44 * UiScale), (int)(48 * UiScale)));
            }

            if (previousStatus != _session.Status)
            {
                _statusLabel.Text = _session.Status;
            }

            if (previousIndex != _session.Index)
            {
                ShowPosition();
            }
        }

        private void ShowPosition(bool animate = true)
        {
            if (_session.Active && _session.Index < _session.Document.Messages.Length && _editor.IsHandleCreated)
            {
                int line = _editor.GetLineFromCharIndex(_session.Document.Offsets[_session.Index]);
                int last = _editor.GetLineFromCharIndex(_session.Document.Offsets[_session.Index] + _session.Document.Messages[_session.Index].Length - 1);
                _scrollRail.Follow(line, last, animate && !_seeking);
            }

            _editor.RedrawView();
            Invalidate(new Rectangle(0, Height - (int)Math.Ceiling(54 * UiScale), Width, (int)Math.Ceiling(54 * UiScale)));
        }

        private bool IsOverProgressBar(Point pt)
        {
            float z = UiScale;
            return pt.X >= 41 * z && pt.X <= Width - 147 * z && Math.Abs(pt.Y - Height + 16 * z) <= 10 * z;
        }

        private void Seek(int x)
        {
            float z = UiScale;
            double ratio = Math.Max(0, Math.Min(1, (x - 48 * z) / (Width - 202 * z)));
            _session.Seek((int)Math.Round(ratio * (_session.Document.Messages.Length - 1)));
            _statusLabel.Text = _session.Status;
            ShowPosition();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Cursor.Current = IsOverProgressBar(e.Location) ? LinkCursor : Cursors.Arrow;
            if (_seeking && Capture)
            {
                Seek(e.X);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_seeking && e.Button == MouseButtons.Left)
            {
                Seek(e.X);
                _seeking = false;
                Capture = false;
            }

            base.OnMouseUp(e);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture)
            {
                _seeking = false;
            }

            base.OnMouseCaptureChanged(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _settingsPanel.Dismiss();
            LeaveEditor();
            if (e.Button == MouseButtons.Left && _session.Document.Messages.Length > 0 && IsOverProgressBar(e.Location))
            {
                if (_playbackTimer.Enabled)
                {
                    Pause();
                    if (!_session.Active)
                    {
                        return;
                    }
                }

                if (_session.EnterHeld)
                {
                    return;
                }

                if (!_session.Active)
                {
                    _session.Seek(0);
                }

                _seeking = true;
                Capture = true;
                _editor.Select(0, 0);
                UpdatePlaybackControls();
                Seek(e.X);
                return;
            }

            if (e.Button == MouseButtons.Left && e.Y < 40 * UiScale)
            {
                ReleaseCapture();
                SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
            }
        }
    }
}
