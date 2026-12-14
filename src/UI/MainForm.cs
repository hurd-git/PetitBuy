using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace PetitBuy
{
    internal sealed partial class MainForm : Form
    {
        private const float UiZoom = 1.2f;
        private float UiScale
        {
            get
            {
                return UiZoom * _layoutDpi / 96f;
            }
        }

        private Size WindowSize
        {
            get
            {
                return Size.Round(new SizeF(400 * UiScale, 250 * UiScale));
            }
        }

        private readonly IDesktop _desktop;
        private readonly PlaybackSession _session;
        internal bool IsReady
        {
            get
            {
                return _session.Document.Messages.Length == 0 && !_playButton.Enabled;
            }
        }

        private readonly Editor _editor;
        private readonly Label _statusLabel = new SmoothStatus
        {
            TextAlign = ContentAlignment.MiddleLeft
        };
        private readonly AnimatedButton _playButton = new AnimatedButton("play"),
            _stopButton = new AnimatedButton("stop"),
            _closeButton = new AnimatedButton("x"),
            _minimizeButton = new AnimatedButton("min");
        private readonly AnimatedButton _settingsButton = new AnimatedButton("keys");
        private readonly SettingsPanel _settingsPanel = new SettingsPanel();
        private readonly AnimatedButton _themeButton = new AnimatedButton("skin");
        private PlaybackRail _scrollRail;
        private bool _editorHot;
        private readonly FrameClock _frames;

        public MainForm(IDesktop desktop, IPlaybackClock clock)
        {
            _desktop = desktop;
            _editor = new Editor(desktop)
            {
                Multiline = true,
                AcceptsReturn = true,
                ScrollBars = ScrollBars.None,
                MaxLength = 0
            };
            _session = new PlaybackSession(desktop, clock);
            var config = SettingsStore.Load();
            _stopKey.Key = config.Stop;
            _playKey.Key = config.Play;
            _intervals = config.Timing;
            _theme = config.Theme;
            _frames = new FrameClock(this);
            _limitMotion = new Motion(this, AdvanceLimit);
            ConfigureWindow();
            InitializeControls();
            BindEvents();
            LoadDocument();
        }

        private void ConfigureWindow()
        {
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false;
            DoubleBuffered = true;
            Text = "星布谷地 · 梗力收购";
            // ExtractAssociatedIcon rejects UNC paths. Fall back to the standard window icon.
            try
            {
                var appIcon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (appIcon != null)
                {
                    Icon = appIcon;
                    Disposed += delegate
                    {
                        appIcon.Dispose();
                    };
                }
            }
            catch (ArgumentException ex)
            {
                Trace.TraceWarning(ex.Message);
            }

            StartPosition = FormStartPosition.Manual;
            Location = Screen.FromPoint(Cursor.Position).WorkingArea.Location;
            BackColor = _brown;
            ForeColor = _cream;
            TopMost = true;
        }

        private void InitializeControls()
        {
            _editor.BorderStyle = BorderStyle.None;
            _statusLabel.AutoEllipsis = false;
            _scrollRail = new PlaybackRail(_editor);
            _editor.ScrollRail = _scrollRail;
            ApplySkin();
            var display = new Editor.Display(_editor);
            Controls.AddRange(new Control[] { display, _editor, _statusLabel, _stopButton, _playButton, _minimizeButton, _closeButton, _themeButton, _scrollRail, _settingsButton, _settingsPanel });
            display.Bounds = _editor.Bounds;
            display.BringToFront();
            _settingsButton.AccessibleName = "设置";
            TrackEditorHover(display);
            _editor.TabStop = false;
            ActiveControl = _statusLabel;
            _themeButton.AccessibleName = "切换外观";
        }

        private void BindEvents()
        {
            _settingsButton.Click += delegate
            {
                _settingsPanel.OpenPanel();
            };
            _statusLabel.MouseDown += delegate
            {
                LeaveEditor();
            };
            _scrollRail.MouseDown += delegate
            {
                LeaveEditor();
            };
            _themeButton.Click += delegate
            {
                CycleTheme();
            };
            _editor.GotFocus += delegate
            {
                Invalidate();
            };
            _editor.LostFocus += delegate
            {
                Invalidate();
            };
            _minimizeButton.Click += delegate
            {
                WindowState = FormWindowState.Minimized;
            };
            _closeButton.Click += delegate
            {
                Close();
            };
            Load += delegate
            {
                var area = Screen.FromControl(this).WorkingArea;
                ApplyWindowDpi(ReadWindowDpi(), area, true);
            };
            LocationChanged += delegate
            {
                _frames.RefreshRate();
            };
            Resize += delegate
            {
                if (!_applyingDpi && WindowState != FormWindowState.Minimized && Height > 150)
                {
                    Arrange();
                }
            };
            _editor.TextChanged += delegate
            {
                if (!_session.Active)
                {
                    LoadDocument();
                }
            };
            _editor.LimitReached += ShowLimit;
            _limitTimer.Tick += delegate
            {
                _limitTimer.Stop();
                AdvanceLimit();
            };
            Disposed += delegate
            {
                _limitMotion.Dispose();
                _limitTimer.Dispose();
                _playbackTimer.Dispose();
                _frames.Dispose();
                if (_uiFont != null)
                {
                    _uiFont.Dispose();
                    _editorFont.Dispose();
                }
            };
            Shown += delegate
            {
                EnableMinimizeAnimation();
                ActiveControl = _statusLabel;
                if (_stopKey.Missing || _playKey.Missing)
                {
                    _statusLabel.Text = "快捷键未绑定 · 点击设置修改";
                }
            };
            // 开始时允许留在本窗体等待切出。用户切走后再次激活本窗体，立即暂停。
            Activated += delegate
            {
                Pause();
            };
            Deactivate += delegate
            {
                _settingsPanel.CancelEdit();
            };
            _playButton.Click += delegate
            {
                HandlePlayRequest();
            };
            _stopButton.Click += delegate
            {
                StopAndReset();
            };
            _playbackTimer.Tick += delegate
            {
                try
                {
                    Tick();
                }
                catch (Exception ex)
                {
                    Pause(ex.Message);
                }
            };
            FormClosing += delegate
            {
                if (_session.Active)
                {
                    End("已关闭");
                }
            };
        }

        private void LoadDocument()
        {
            _session.Load(_editor.AcceptedText);
            _statusLabel.Text = _session.Status;
            _playButton.Enabled = _session.Document.Messages.Length > 0;
            _stopButton.Enabled = false;
            _editor.RedrawView();
            Invalidate(new Rectangle(0, Height - (int)(54 * UiScale), Width, (int)(54 * UiScale)));
        }

        private void LeaveEditor()
        {
            if (ActiveControl == _editor || _editor.Focused)
            {
                ActiveControl = _statusLabel;
            }

            if (_editor.SelectionLength != 0)
            {
                _editor.DeselectAll();
            }
        }
    }
}
