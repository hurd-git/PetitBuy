using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace PetitBuy
{
    // Opt-in measurement, compiled only with the isolated Regression.cs stubs.
    // Timings are WM_PAINT completions in an offscreen form, not monitor presents.
    internal sealed partial class MainForm
    {
        private sealed class PaintMeter : NativeWindow, IDisposable
        {
            public List<double> Time = new List<double>(), Cost = new List<double>();
            public List<int> Position = new List<int>();
            public Func<int> Sample;

            public PaintMeter(Control c)
            {
                AssignHandle(c.Handle);
            }

            public void Clear()
            {
                Time.Clear();
                Cost.Clear();
                Position.Clear();
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg != 15)
                {
                    base.WndProc(ref m);
                    return;
                }

                double t = Now;
                base.WndProc(ref m);
                double end = Now;
                Cost.Add(end - t);
                Time.Add(end);
                if (Sample != null)
                {
                    Position.Add(Sample());
                }
            }

            public void Dispose()
            {
                ReleaseHandle();
            }
        }

        private sealed class Stats
        {
            public List<double> Gaps = new List<double>(), Cost = new List<double>(), First = new List<double>();
            public int Frames;

            public void Add(PaintMeter m, double origin)
            {
                if (m.Time.Count > 0)
                {
                    First.Add(m.Time[0] - origin);
                }

                Frames += m.Time.Count;
                Cost.AddRange(m.Cost);
                for (int k = 1; k < m.Time.Count; k++)
                {
                    Gaps.Add(m.Time[k] - m.Time[k - 1]);
                }
            }

            private static double P(List<double> list, double p)
            {
                if (list.Count == 0)
                {
                    return 0;
                }

                var sorted = list.OrderBy(x => x).ToArray();
                return sorted[(int)Math.Ceiling(sorted.Length * p) - 1];
            }

            public void Print(string name)
            {
                Console.WriteLine("{0,-16} frames {1,4} first50 {2,5:F1} gap50 {3,5:F1} gap95 {4,5:F1} max {5,5:F1} >33.3 {6}/{7} paint95 {8,5:F1}", name, Frames, P(First, .5), P(Gaps, .5), P(Gaps, .95), P(Gaps, 1), Gaps.Count(x => x > 1000.0 / 30), Gaps.Count, P(Cost, .95));
            }
        }

        private static BindingFlags _fields = BindingFlags.Instance | BindingFlags.NonPublic;

        private static void ButtonState(AnimatedButton b, bool hot, bool down)
        {
            // Do not capture the user's mouse or issue commands to the desktop.
            typeof(AnimatedButton).GetField("_hot", _fields).SetValue(b, hot);
            typeof(AnimatedButton).GetField("_armed", _fields).SetValue(b, down ? b.Symbol : null);
            typeof(AnimatedButton).GetMethod("Animate", _fields).Invoke(b, null);
        }

        private static float Level(AnimatedButton b)
        {
            return (float)typeof(AnimatedButton).GetField("_level", _fields).GetValue(b);
        }

        private static void Measure(PaintMeter meter, Stats summary, Action run, int wait)
        {
            meter.Clear();
            double t = Now;
            run();
            Pump(wait);
            summary.Add(meter, t);
        }

        // WM_PAINT can have an empty clip when the window is offscreen. Also time
        // a full, unclipped OnPaint into a reused surface, with no screen capture.
        private static void RenderCost(Control control, string label, Action<int> setFrame)
        {
            var paint = control.GetType().GetMethod("OnPaint", _fields);
            using (var image = new Bitmap(control.Width, control.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(image))
            using (var ev = new PaintEventArgs(g, control.ClientRectangle))
            {
                var elapsed = new List<double>();
                for (int n = 0; n < 26; n++)
                {
                    setFrame(n);
                    var saved = g.Save();
                    double t = Now;
                    paint.Invoke(control, new object[] { ev });
                    g.Flush(System.Drawing.Drawing2D.FlushIntention.Sync);
                    if (n >= 2)
                    {
                        elapsed.Add(Now - t);
                    }

                    g.Restore(saved);
                }

                elapsed.Sort();
                Console.WriteLine("Raster {0,-17} median {1,5:F1}ms p95 {2,5:F1}ms >16.7 {3}/24", label, elapsed[11], elapsed[22], elapsed.Count(t => t > 1000.0 / 60));
            }
        }

        private void FullFrames(Control view, string line)
        {
            foreach (int count in new[]
            {
                35,
                1200
            })
            {
                Reset(string.Join("\r\n", Enumerable.Repeat(line, count)));
                TogglePlayback();
                _playbackTimer.Stop();
                RenderCost(view, "editor " + count, n =>
                {
                    _session.Seek(count / 2 - 10 + n);
                    ShowPosition(false);
                });
                StopAndReset();
            }

            Reset(line);
            Pump(80);
            RenderCost(_playButton, "button", n =>
            {
            });
            _settingsPanel.OpenPanel();
            Pump(300);
            var progress = typeof(SettingsPanel).GetField("_amount", _fields);
            RenderCost(_settingsPanel, "popup moving", n => progress.SetValue(_settingsPanel, .04f + .011f * n));
            progress.SetValue(_settingsPanel, 1f);
            RenderCost(_settingsPanel, "popup settled", n =>
            {
            });
            _settingsPanel.Dismiss();
            Pump(100);
        }

        private void HighRate(Control view, string line)
        {
            Reset(string.Join("\r\n", Enumerable.Repeat(line, 1200)));
            TogglePlayback();
            _playbackTimer.Stop();
            _session.Seek(600);
            ShowPosition(false);
            Pump(150);
            int hz = _frames.Hz;
            var paint = view.GetType().GetMethod("OnPaint", _fields);
            using (var image = new Bitmap(view.Width, view.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(image))
            using (var ev = new PaintEventArgs(g, view.ClientRectangle))
            {
                var stats = new Stats();
                var probe = new Motion(this, delegate
                {
                    var saved = g.Save();
                    double t = Now;
                    paint.Invoke(view, new object[] { ev });
                    g.Flush(System.Drawing.Drawing2D.FlushIntention.Sync);
                    double end = Now;
                    g.Restore(saved);
                    stats.Cost.Add(end - t);
                    stats.First.Add(end);
                });
                double started = Now;
                try
                {
                    _frames.ApplyRate(144);
                    MarkSent();
                    probe.Start();
                    Pump(380);
                    MarkSent();
                    Pump(380);
                }
                finally
                {
                    probe.Stop();
                    _frames.ApplyRate((uint)hz);
                }

                stats.Frames = stats.First.Count;
                for (int j = 1; j < stats.Frames; j++)
                {
                    stats.Gaps.Add(stats.First[j] - stats.First[j - 1]);
                }

                stats.First.Clear();
                stats.Print("120Hz + editor");
                Check(stats.Frames > 2 && stats.Frames <= (Now - started) * .12 + 2 && _frames.Hz == hz, "capped animation and monitor restore");
            }

            StopAndReset();
            Pump(160);
            Check(!_frames.Active, "no active animations after high refresh");
            var step = typeof(FrameClock).GetField("_step", _fields);
            int calls = 0;
            double slowest = 0;
            var busy = new Motion(this, delegate
            {
                if (++calls <= 4)
                {
                    System.Threading.Thread.Sleep(20);
                }

                slowest = Math.Max(slowest, (double)step.GetValue(_frames));
            });
            try
            {
                _frames.ApplyRate(144);
                busy.Start();
                Pump(600);
                double recovered = (double)step.GetValue(_frames);
                Console.WriteLine("Overload step {0:F1}ms; recovered {1:F1}ms", slowest, recovered);
                Check(slowest > 9 && recovered < slowest, "backoff and recovery");
            }
            finally
            {
                busy.Stop();
                _frames.ApplyRate((uint)hz);
            }
        }

        private void MeasureMotion()
        {
            Console.WriteLine("Form {0} x {1}, {2} DPI, {3}px row, target {4}Hz", Width, Height, _windowDpi, _editor.RowHeight, _frames.Hz);
            Check(FrameClock.Cap(144) == 120 && FrameClock.Cap(120) == 120 && FrameClock.Cap(75) == 75 && FrameClock.Cap(60) == 60 && FrameClock.Cap(0) == 60, "monitor rate limits");
            var buttons = new Stats();
            var icon = new Stats();
            var opening = new Stats();
            var scroll = new Stats();
            var large = new Stats();
            var view = Controls.OfType<Editor.Display>().Single();
            using (var form = new PaintMeter(this))
            using (var page = new PaintMeter(view))
            using (var popup = new PaintMeter(_settingsPanel))
            {
                page.Sample = delegate
                {
                    return _scrollRail.FirstRow * _editor.RowHeight + _scrollRail.PixelOffset;
                };
                string line = "星布谷地里住着一颗孤独的辣椒，它有着火红的外表、挺拔的身姿，以及一种毫无根据的笃定。";
                Reset(string.Join("\r\n", Enumerable.Repeat(line, 35)));
                Pump(120);
                for (_theme = 0; _theme < 3; _theme++)
                {
                    ApplySkin();
                    Pump(70);
                    _stopButton.Enabled = true;
                    foreach (var key in new[]
                    {
                        _playButton,
                        _stopButton,
                        _settingsButton,
                        _minimizeButton,
                        _closeButton,
                        _themeButton
                    })
                    {
                        using (var meter = new PaintMeter(key))
                        {
                            Measure(meter, buttons, () => ButtonState(key, true, false), 155);
                            Check(Math.Abs(Level(key) - 1) < .001, "hover " + key.Symbol);
                            Measure(meter, buttons, () => ButtonState(key, true, true), 165);
                            Check(Math.Abs(Level(key) + 1) < .001, "press " + key.Symbol);
                            ButtonState(key, false, true);
                            Check(Math.Abs(Level(key) + 1) < .001, "held outside " + key.Symbol);
                            Measure(meter, buttons, () => ButtonState(key, false, false), 145);
                            Check(Math.Abs(Level(key)) < .001, "release " + key.Symbol);
                        }
                    }

                    _stopButton.Enabled = false;
                    using (var meter = new PaintMeter(_playButton))
                    {
                        Measure(meter, icon, () => _playButton.SetPlaying(true), 140);
                        Measure(meter, icon, () => _playButton.SetPlaying(false), 140);
                        ButtonState(_playButton, true, true);
                        Pump(18);
                        ButtonState(_playButton, true, false);
                        Pump(230);
                        Check(Math.Abs(Level(_playButton) - 1) < .001, "fast tap");
                        ButtonState(_playButton, false, false);
                        Pump(130);
                    }

                    for (int k = 0; k < 2; k++)
                    {
                        double t = Now;
                        popup.Clear();
                        _settingsPanel.OpenPanel();
                        double prepared = Now - t;
                        Pump(310);
                        opening.Add(popup, t);
                        Console.WriteLine("theme {0} setup {1:F1}ms, open paints {2}", _theme, prepared, popup.Time.Count);
                        var levels = (float[])typeof(SettingsPanel).GetField("_hoverLevel", _fields).GetValue(_settingsPanel);
                        var move = typeof(SettingsPanel).GetMethod("OnMouseMove", _fields);
                        int row = k == 0 ? 68 : 176;
                        move.Invoke(_settingsPanel, new object[] { new MouseEventArgs(MouseButtons.None, 0, Width / 2, Height * row / 250, 0) });
                        Check(levels[k * 2] == 0 && _frames.Active, "settings hover starts gradually");
                        Pump(110);
                        Check(levels[k * 2] == 1 && !_frames.Active, "settings hover settles");
                        var push = (float[])typeof(SettingsPanel).GetField("_pushLevel", _fields).GetValue(_settingsPanel);
                        typeof(SettingsPanel).GetMethod("OnMouseDown", _fields).Invoke(_settingsPanel, new object[] { new MouseEventArgs(MouseButtons.Left, 1, Width / 4, Height * row / 250, 0) });
                        Pump(90);
                        move.Invoke(_settingsPanel, new object[] { new MouseEventArgs(MouseButtons.None, 0, 1, 1, 0) });
                        Pump(80);
                        Check(push[k * 2] == 1, "settings hold outside");
                        typeof(SettingsPanel).GetMethod("OnMouseUp", _fields).Invoke(_settingsPanel, new object[] { new MouseEventArgs(MouseButtons.Left, 1, 1, 1, 0) });
                        Pump(140);
                        Check(levels[k * 2] == 0 && push[k * 2] == 0 && !_frames.Active, "settings hover and press clear");
                        PopupRow(MouseButtons.Left, 20, 120, 20, 120);
                        Pump(100);
                        Check(!_settingsPanel.Visible && _settingsPanel.FramesReleased, "short fade on release");
                    }

                    _settingsPanel.OpenPanel();
                    Pump(45);
                    _settingsPanel.Dismiss();
                    Pump(100);
                    Check(!_settingsPanel.Visible && _settingsPanel.FramesReleased && !_frames.Active, "early dismiss");
                    TogglePlayback();
                    _playbackTimer.Stop();
                    _session.Seek(6);
                    ShowPosition(false);
                    Pump(60);
                    for (int k = 0; k < 3; k++)
                    {
                        form.Clear();
                        Measure(page, scroll, MarkSent, 400);
                        Check(page.Position.Count > 2 && page.Position.SequenceEqual(page.Position.OrderBy(x => x)), "scroll forward");
                        Check(form.Time.Count > 2 && Math.Abs(_scrollRail.Progress - _session.Index / (double)(_session.Document.Messages.Length - 1)) < .0001, "progress follows scroll");
                        if (k == 0)
                        {
                            Console.WriteLine("theme {0} footer paints {1}, text paints {2}", _theme, form.Time.Count, page.Time.Count);
                        }
                    }

                    StopAndReset();
                    Pump(60);
                }

                _theme = 0;
                ApplySkin();
                Pump(80);
                Reset(string.Join("\r\n", Enumerable.Repeat(line, 1200)));
                TogglePlayback();
                _playbackTimer.Stop();
                _session.Seek(600);
                ShowPosition(false);
                Pump(80);
                for (int k = 0; k < 4; k++)
                {
                    Measure(page, large, MarkSent, 410);
                }

                StopAndReset();
                Reset("测试");
                Pump(90);
                TogglePlayback();
                Pump(150);
                form.Clear();
                At(3000);
                Pump(75);
                Console.WriteLine("Footer paints on first paste before Enter: " + form.Time.Count);
                Check(form.Time.Count > 0, "countdown switches to airplane");
                At(3500);
                At(3620);
                Pump(90);
                form.Clear();
                ShowLimit();
                Pump(250);
                form.Clear();
                Pump(1600);
                Console.WriteLine("Form paints in static warning hold (1600ms): " + form.Time.Count);
                Check(form.Time.Count == 0 && !_frames.Active, "static warning yields to idle");
                Pump(450);
                Check(!_limitTimer.Enabled && !_frames.Active, "limit timer settled");
                form.Clear();
                page.Clear();
                Pump(300);
                Console.WriteLine("Idle 300ms paints: form " + form.Time.Count + " text " + page.Time.Count);
                buttons.Print("buttons");
                icon.Print("play/pause");
                opening.Print("popup open");
                scroll.Print("scroll 35");
                large.Print("scroll 1200");
                FullFrames(view, line);
                HighRate(view, line);
            }
        }

        private sealed partial class SettingsPanel
        {
            // 采样深色主题的“消息间隔”。扣除弹窗的缩放后，文字重心应保持稳定。
            public void CheckLabelMotion()
            {
                var xs = new List<double>();
                var ys = new List<double>();
                var times = new List<double>();
                bool hits = true;
                using (var image = new Bitmap(Width, Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
                using (var g = Graphics.FromImage(image))
                using (var args = new PaintEventArgs(g, ClientRectangle))
                {
                    // 固定采样 250 ms 内的 30 帧。计时不包含后面的像素读取。
                    for (int frame = 0; frame <= 30; frame++)
                    {
                        _amount = frame / 30f;
                        var state = g.Save();
                        double start = Now;
                        OnPaint(args);
                        g.Flush(System.Drawing.Drawing2D.FlushIntention.Sync);
                        double elapsed = Now - start;
                        g.Restore(state);
                        if (frame > 0 && frame < 30)
                        {
                            times.Add(elapsed);
                        }

                        double zoom = ScaleAt(_amount);
                        int xKey = (int)Math.Round(Width * (.5 + (CapCenter / 400.0 - .5) * zoom));
                        int yKey = (int)Math.Round(Height * (.5 + (PlayY / 250.0 - .5) * zoom));
                        hits &= Hit(Logical(new Point(xKey, yKey))) == OwnerForm._playKey;
                        if (frame < 5)
                        {
                            continue; // 淡入时背景会影响文字亮度。
                        }

                        double sum = 0, xSum = 0, ySum = 0;
                        for (int y = Height * 57 / 250; y < Height * 80 / 250; y++)
                        {
                            for (int x = Width * 67 / 400; x < Width * 131 / 400; x++)
                            {
                                double ink = Math.Max(0, image.GetPixel(x, y).R - 90);
                                sum += ink;
                                xSum += ink * (x + .5);
                                ySum += ink * (y + .5);
                            }
                        }

                        xs.Add((xSum / sum - Width / 2.0) / zoom);
                        ys.Add((ySum / sum - Height / 2.0) / zoom);
                    }
                }

                times.Sort();
                double dx = xs.Max() - xs.Min(), dy = ys.Max() - ys.Min();
                Console.WriteLine("Panel {0}x{1} drift={2:F3}x{3:F3}px median={4:F2}ms p95={5:F2}ms",
                    Width, Height, dx, dy, times[14], times[27]);
                Check(dx < .35 && dy < .35, "settings label stays aligned through overshoot and settling");
                Check(hits && _blurred.Size == ClientSize && _panel.Size == ClientSize, "panel hit test and DPI caches");
            }

            public bool FramesReleased
            {
                get { return _backdrop == null && _blurred == null && _panel == null && _hint == null && _scaler == null; }
            }
        }

        private void CheckPopupScales()
        {
            _theme = 0;
            ApplySkin();
            var displays = new[,]
            {
                { 1280, 720, 100 }, { 1366, 768, 125 }, { 1920, 1080, 100 }, { 1920, 1080, 125 },
                { 1920, 1080, 150 }, { 2560, 1440, 150 }, { 2560, 1440, 175 }, { 3440, 1440, 125 },
                { 3840, 2160, 200 }, { 3840, 2160, 225 }, { 3840, 2160, 250 }, { 3840, 2160, 300 },
                { 1280, 720, 250 }
            };
            for (int i = 0; i < displays.GetLength(0); i++)
            {
                var area = new Rectangle(-7000, -6000, displays[i, 0], displays[i, 1]);
                int percent = displays[i, 2];
                ApplyWindowDpi(96 * percent / 100, area, true);
                Console.Write("{0}x{1} {2}% ", area.Width, area.Height, percent);
                Check(Width <= area.Width && Height <= area.Height && _settingsPanel.Bounds == ClientRectangle,
                    "settings fit the display");
                if (i == 0)
                {
                    _settingsPanel.OpenPanel();
                    Pump(320);
                }

                _settingsPanel.CheckLabelMotion();
            }

            Check(!_frames.Active, "no idle frames after resize");
            PopupRow(MouseButtons.Left, 290, 68, 290, 68);
            bool editing = _settingsPanel.NumberKey(Keys.D3);
            ApplyWindowDpi(120, new Rectangle(-6000, -6000, 1920, 1080), true);
            using (var image = new Bitmap(Width, Height))
            {
                _settingsPanel.DrawToBitmap(image, ClientRectangle);
            }

            Check(editing && _settingsPanel.NumberKey(Keys.D1), "numeric input survives DPI change");
            _settingsPanel.NumberKey(Keys.Escape);
            _settingsPanel.Dismiss();
            Pump(100);
            Check(_settingsPanel.FramesReleased, "popup buffers released");
        }

        public static int TestMotion()
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Application.EnableVisualStyles();
            try
            {
                Typeface.Load();
                using (var f = new MainForm())
                {
                    f.TopMost = false;
                    f.ShowInTaskbar = false;
                    f.Load += delegate
                    {
                        f.Location = new Point(-5000, -5000);
                    };
                    f.Show();
                    Pump(120);
                    f.MeasureMotion();
                    f.CheckPopupScales();
                    f.Close();
                }
            }
            finally
            {
                Typeface.Release();
            }

            Console.WriteLine("Checks=" + _checks + " failures=" + _failed);
            return _failed == 0 ? 0 : 1;
        }
    }

    class MotionTests
    {
        [STAThread]
        public static int Main()
        {
            return MainForm.TestMotion();
        }
    }
}
