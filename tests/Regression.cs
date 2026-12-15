using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PetitBuy
{
    internal sealed partial class MainForm
    {
        // Only the test build links these substitutes. No global key registration, clipboard or real input.
        private MainForm() : this(CreateTestDesktop(), new TestClock())
        {
        }

        private static IDesktop CreateTestDesktop()
        {
            if (!Path.GetFileName(Application.StartupPath).StartsWith("PetitBuy-Tests-", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Use tests/Run.ps1");
            }

            return new FakeDesktop();
        }

        private sealed class TestClock : IPlaybackClock
        {
            public static long Time;
            public long ElapsedMilliseconds
            {
                get
                {
                    return Time;
                }
            }

            public void Restart()
            {
                Time = 0;
            }
        }

        private sealed class FakeDesktop : IDesktop
        {
            public readonly HashSet<int> Registered = new HashSet<int>();

            public IntPtr ForegroundWindow()
            {
                return _foreground;
            }

            public bool HasModifiers()
            {
                return _modifier != 0;
            }

            public uint Send(KeyboardInput[] events)
            {
                return SendInput((uint)events.Length, events, KeyboardInput.NativeSize);
            }

            public string ReadClipboard()
            {
                return TestClipboard.GetText();
            }

            public void WriteClipboard(string message)
            {
                TestClipboard.SetText(message);
            }

            public bool Register(IntPtr h, int id, int modifiers, Keys key)
            {
                if (key == Keys.None)
                {
                    throw new InvalidOperationException("unbound shortcut passed to Register");
                }

                return key != Keys.F11 && Registered.Add(id);
            }

            public bool Unregister(IntPtr h, int id)
            {
                return Registered.Remove(id);
            }
        }

        private void MarkSent()
        {
            _session.MarkSent();
            _statusLabel.Text = _session.Status;
            ShowPosition();
        }

        private static IntPtr _foreground = (IntPtr)11;
        private static int _modifier;
        private static List<string> _log = new List<string>();
        private static class TestClipboard
        {
            public static bool Busy;
            public static Action AfterCopy;

            public static void SetText(string text)
            {
                if (Busy)
                {
                    throw new System.Runtime.InteropServices.ExternalException("busy");
                }

                _log.Add("clip:" + text);
                if (AfterCopy != null)
                {
                    AfterCopy();
                }
            }

            public static string GetText()
            {
                return "";
            }
        }

        private static int? _acceptedCount;
        private static int _rejectReleases;

        private static uint SendInput(uint n, KeyboardInput[] events, int size)
        {
            if (_rejectReleases > 0 && n == 1 && (events[0].Flags & 2) != 0)
            {
                _rejectReleases--;
                return 0;
            }

            int count = _acceptedCount ?? (int)n;
            _acceptedCount = null;
            foreach (var key in events.Take(count))
            {
                string name = key.Scan == 28 ? "enter" : key.Key == 17 ? "ctrl" : key.Key == 86 ? "v" : "?";
                _log.Add(name + ((key.Flags & 2) == 0 ? "+" : "-"));
            }

            return (uint)count;
        }

        protected override bool ShowWithoutActivation
        {
            get
            {
                return true;
            }
        }

        private static int _checks, _failed;

        private static void Check(bool ok, string label)
        {
            _checks++;
            if (!ok)
            {
                Console.WriteLine("FAIL " + label);
                _failed++;
            }
        }

        // Wait for UI messages instead of sleeping through a frame on low-resolution clocks.
        [DllImport("user32.dll")]
        private static extern uint MsgWaitForMultipleObjectsEx(uint count, IntPtr handles, uint ms, uint mask, uint flags);
        private static double Now
        {
            get
            {
                return Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
            }
        }

        private static void Pump(int ms)
        {
            double end = Now + ms;
            do
            {
                Application.DoEvents();
                int left = (int)Math.Ceiling(end - Now);
                if (left > 0)
                {
                    MsgWaitForMultipleObjectsEx(0, IntPtr.Zero, (uint)left, 0x04ff, 4);
                }
            }
            while (Now < end);
            Application.DoEvents();
        }

        private void Wait(int duration)
        {
            Pump(duration);
        }

        private void Type(char c)
        {
            SendMessage(_editor.Handle, 0x102, (IntPtr)(int)c, IntPtr.Zero);
        }

        private void Reset(string text)
        {
            if (_session.Active)
            {
                StopAndReset();
            }

            _editor.Text = "";
            _editor.PasteText(text);
            _editor.Select(0, 0);
            _log.Clear();
            _foreground = (IntPtr)11;
            _modifier = 0;
        }

        private void At(long ms)
        {
            TestClock.Time = ms;
            Tick();
        }

        private void InputCases()
        {
            Check(!_session.Active && !_editor.Focused && _editor.Text == "" && !_playButton.Enabled && !_stopButton.Enabled, "empty startup");
            foreach (char c in "中，。a1")
            {
                int cap = c < 128 ? 199 : 50;
                string full = new string (c, cap);
                Reset(full);
                _editor.Select(cap, 0);
                Type(c);
                Check(_editor.Text == full && _session.Document.Messages.Length == 1, "typed limit " + c);
                _editor.PasteText(c.ToString());
                Check(_session.Document.Messages.Length == 2 && _session.Document.Messages[0] == full && _session.Document.Messages[1] == c.ToString(), "paste at limit " + c);
            }

            Check(MessageRules.Fits(new string ('中', 49) + "123") && !MessageRules.Fits(new string ('中', 49) + "1234"), "mixed boundary");
            PasteBreakCases();
            Reset("甲乙\r\n丙");
            Type('\r');
            Check(_editor.Text == "甲乙\r\n丙", "head");
            _editor.Select(1, 0);
            Type('\r');
            Check(_editor.Text == "甲\r\n乙\r\n丙", "middle");
            _editor.Select(1, 0);
            Type('\r');
            Type('\r');
            Check(_editor.Text == "甲\r\n\r\n乙\r\n丙" && _editor.SelectionStart == 3, "single draft");
            Reset("甲\r\n\r\n乙\r\n\r\n丙");
            _editor.Select(5, 1);
            Type('\b');
            Check(_editor.Text == "甲\r\n\r\n丙" && _editor.SelectionStart == 3, "merge drafts");
            string a = new string ('中', 50);
            Reset(a + "\r\n乙");
            _editor.Select(52, 0);
            Type('\b');
            Check(_editor.Text == a + "\r\n乙", "overlong merge");
            Reset(a);
            _editor.Select(20, 3);
            _editor.PasteText("啦啦啦啦");
            Check(_session.Document.Messages.Length == 2 && string.Concat(_session.Document.Messages) == a.Remove(20, 3).Insert(20, "啦啦啦啦"), "paste selection");
            Reset("甲\n\n\n乙\r丙\r\n丁");
            Check(_session.Document.Messages.SequenceEqual(new[] { "甲", "乙", "丙", "丁" }), "line endings");
            Reset(string.Concat(Enumerable.Repeat("😀", 101)));
            Check(_session.Document.Messages.Select(x => x.Length).SequenceEqual(new[] { 100, 100, 2 }), "surrogate pairs");
            var rng = new Random(210);
            string[] chars =
            {
                "a",
                "1",
                "文",
                "，",
                "。",
                "😀",
                "!",
                "？"
            };
            for (int t = 0; t < 150; t++)
            {
                string text = string.Concat(Enumerable.Range(1, rng.Next(1, 501)).Select(n => chars[rng.Next(chars.Length)]));
                Reset(text);
                Check(string.Concat(_session.Document.Messages) == text && _session.Document.Messages.All(MessageRules.Fits), "paste roundtrip " + t);
            }
        }

        // 在测试程序集内提供组词内容，走正式版的编辑、绘制和光标代码，不向桌面发送按键。
        private sealed partial class Editor
        {
            public void BeginIme()
            {
                SendMessage(Handle, 0x10D, IntPtr.Zero, IntPtr.Zero);
                SendMessage(Handle, 0x10F, IntPtr.Zero, (IntPtr)0x8);
            }

            public void FinishIme(string result)
            {
                if (result.Length != 0)
                {
                    CommitImeResult(result);
                }

                SendMessage(Handle, 0x10E, IntPtr.Zero, IntPtr.Zero);
            }

            public Color BackgroundAt(int index)
            {
                Point pos = GetPositionFromCharIndex(index);
                using (var frame = new Bitmap(Width, Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
                {
                    using (var g = Graphics.FromImage(frame))
                    {
                        DrawFrame(g);
                    }

                    return frame.GetPixel(pos.X + 2, pos.Y + 1);
                }
            }

            public bool CaretInSync()
            {
                Point pos;
                return !Focused || (GetCaretPos(out pos) && !_lastCaret.IsEmpty && _lastCaret.Location == pos);
            }
        }

        private void EditorUndoCases()
        {
            const string gaps = "甲\r\n\r\n乙\r\n\r\n丙";
            Reset(gaps);
            _editor.Focus();
            _editor.ClearUndo();
            _editor.Select(5, 1);
            Type('\b');
            Check(_editor.Text == "甲\r\n\r\n丙" && _editor.SelectionStart == 3 && _editor.CanUndo, "compact deletion is undoable");
            _editor.Undo();
            Check(_editor.Text == gaps && _session.Document.Text == gaps, "undo restores text and both blank rows");

            string original = new string('林', 49) + "\r\n甲乙";
            foreach (string action in new[] { "Backspace", "Delete", "Clear", "Selection" })
            {
                Reset(original);
                _editor.ClearUndo();
                _editor.Select(49, 0);
                Type('山');
                string accepted = _editor.Text;
                int start = action == "Backspace" ? 52 : 50;
                int length = action == "Clear" || action == "Selection" ? 2 : 0;
                _editor.Select(start, length);
                if (action == "Clear")
                {
                    SendMessage(_editor.Handle, 0x303, IntPtr.Zero, IntPtr.Zero);
                }
                else if (action == "Delete")
                {
                    SendMessage(_editor.Handle, 0x100, (IntPtr)Keys.Delete, IntPtr.Zero);
                }
                else
                {
                    Type('\b');
                }

                Check(_editor.CanUndo && _editor.Text == accepted && _editor.SelectionStart == start &&
                    _editor.SelectionLength == length, "reject without touching selection or undo " + action);
                _editor.Undo();
                Check(_editor.Text == original && _session.Document.Text == original, "undo after rejected " + action);
            }

            LeaveEditor();
        }

        private void EmojiCases()
        {
            string prefix = new string('甲', 49);
            foreach (string symbol in new[] { "👩‍💻", "👨‍👩‍👧‍👦", "👍🏻", "🇨🇳", "1️⃣", "e\u0301", "🏳️‍🌈", "🏴\U000E0067\U000E0062\U000E007F" })
            {
                Reset("");
                _editor.PasteText(prefix + symbol + "明白了");
                Check(_editor.Text == prefix + "\r\n" + symbol + "明白了" &&
                    _editor.SelectionStart == _editor.TextLength && MessageRules.Fits(_editor.Text), "whole symbol " + symbol);
            }

            string flags = new string('甲', 48) + "🇨🇳";
            Reset(flags + "🇫🇷");
            Check(_editor.Text == flags + "\r\n🇫🇷", "flags split only between pairs");
            Reset("保留选区");
            _editor.Select(1, 2);
            _editor.PasteText("新段\r\ne" + new string('\u0301', 51));
            Check(_editor.Text == "保留选区" && _editor.SelectionStart == 1 && _editor.SelectionLength == 2,
                "oversized single sequence rejects entire paste");
        }

        private void ImeCases()
        {
            const string text = "第一段\r\n今天好\r\n第三段";
            Reset(text);
            _editor.Focus();
            _editor.Select(6, 2);
            _editor.BeginIme();
            Check(_editor.Text == text && _editor.AcceptedText == text && _session.Document.Text == text,
                "preedit does not modify the document");
            Check(_editor.BackgroundAt(6).ToArgb() == _paper.ToArgb(), "no highlight during IME composition");
            _editor.FinishIme("");
            Check(_editor.Text == text && _editor.SelectionStart == 6 && _editor.SelectionLength == 2,
                "cancel keeps selection");
            Check(!_editor.Focused || _editor.BackgroundAt(6).ToArgb() == _selection.ToArgb(),
                "cancel restores ordinary selection color");
            _editor.BeginIme();
            _editor.FinishIme("你好");
            Check(_editor.Text == "第一段\r\n今你好\r\n第三段" && _editor.SelectionStart == 8 &&
                _editor.SelectionLength == 0 && _editor.CaretInSync(), "replace selection in second paragraph");
            _editor.Undo();
            Check(_editor.Text == text, "undo whole IME result");

            Reset("甲乙");
            _editor.Select(1, 0);
            _editor.FinishIme("你好");
            Check(_editor.BackgroundAt(1).ToArgb() == _paper.ToArgb() && _editor.SelectionLength == 0 &&
                _editor.CaretInSync(), "result-only IME has no highlight");
            _editor.FinishIme("世界");
            Check(_editor.Text == "甲你好世界乙" && _editor.SelectionStart == 5 && _editor.CaretInSync(),
                "consecutive results before suffix");
            Check(_editor.BackgroundAt(3).ToArgb() == _paper.ToArgb(), "no highlight after consecutive commits");
            _editor.Select(1, 0);
            _editor.SelectedText = "测试";
            Check(_editor.SelectionStart == 3 && _editor.CaretInSync(), "native replacement refreshes painted caret");

            string full = new string('文', 50);
            Reset(full);
            _editor.Select(31, 1);
            _editor.BeginIme();
            _editor.FinishIme("中文");
            Check(_editor.Text == full && _editor.SelectionStart == 31 && _editor.SelectionLength == 1,
                "over-limit result keeps selection");
            _editor.FinishIme("中");
            Check(_editor.Text == full.Remove(31, 1).Insert(31, "中") && _editor.SelectionStart == 32 &&
                _editor.CaretInSync(), "soft wrap and exact limit");
            Reset("甲乙");
            _editor.Select(1, 0);
            Type('a');
            Check(_editor.Text == "甲a乙" && _editor.SelectionStart == 2, "direct English input remains visible");
            LeaveEditor();
        }

        private void PasteBreakCases()
        {
            const string first = "今天刚开场，主持人就问我「你确定？！」";
            const string second = "我把账本摊开，桌上的算盘自己响了起来。";
            const string third = "他拿起算盘一看，珠子上全刻着我的名字。";
            string story = first + second + third;
            Reset(first + second + "\r\n" + story + "\r\n收尾");
            Check(_session.Document.Messages.SequenceEqual(new[] { first + second, first, second, third, "收尾" }),
                "long paste respects manual breaks and closing quotes");

            string clause = new string('甲', 10) + "，" + new string('乙', 10) + "，";
            Reset(clause + clause + clause);
            Check(_session.Document.Messages.SequenceEqual(new[] { clause, clause, clause }), "prefer two clauses");
            const string quote = "“等等！你们怎么还不来！我在山顶冻得都快成冻干了！”";
            Reset("山那边突然传来一声撕心裂肺的怒吼：" + quote + second);
            Check(_session.Document.Messages.Contains(quote), "keep dialogue together");
            const string list = "红色的外套、绿色的帽子、两只小手";
            Reset("我在谷地认识一个朋友，" + list + "，你猜猜看它是谁。" + third);
            Check(_session.Document.Messages.Any(s => s.Contains(list)), "avoid splitting a list");
            Reset(new string('文', 50) + "。");
            Check(_session.Document.Messages.Length == 2 && _session.Document.Messages[1].Length > 1, "no orphan full stop");

            string numbers = new string('数', 20) + "12:30和1,000.50" + new string('个', 40);
            Reset(numbers);
            Check(_session.Document.Messages[0].Contains("12:30和1,000.50"), "keep punctuation in numbers");

            Reset("前\r\n尾");
            _editor.Select(3, 0);
            _editor.PasteText(story);
            Check(_editor.Text == "前\r\n" + first + "\r\n" + second + "\r\n" + third + "尾"
                && _editor.SelectionStart == _editor.Text.Length - 1, "paste caret before existing suffix");
        }

        private void ConfigCases()
        {
            var folder = Application.StartupPath;
            var keysFile = Path.Combine(folder, "hotkeys.ini");
            var timingFile = Path.Combine(folder, "timing.ini");
            var themeFile = Path.Combine(folder, "theme.ini");
            Check(File.Exists(SettingsStore.ConfigPath) && Directory.GetFiles(folder, "*.ini").Length == 1, "only config.ini created");
            string defaults = File.ReadAllText(SettingsStore.ConfigPath);
            Check(defaults.Contains("Stop=F8") && defaults.Contains("Play=F9") && defaults.Contains("MessageMs=3000") && !defaults.Contains("EnterMs=") && defaults.Contains("Theme=Dark"), "complete default config");
            File.Delete(SettingsStore.ConfigPath);
            File.WriteAllText(keysFile, "Stop=F5\r\nPlay=F6");
            File.WriteAllText(timingFile, "MessageMs=7500\r\nEnterMs=900");
            File.WriteAllText(themeFile, "Theme=Snow");
            using (var migrated = new MainForm())
            {
                Check(File.Exists(SettingsStore.ConfigPath) && migrated._stopKey.Key == Keys.F5 && migrated._playKey.Key == Keys.F6 && migrated._intervals.Message == 7000 && _theme == 2, "migrate all legacy files");
                migrated.CycleTheme();
                var saved = SettingsStore.Load();
                Check(saved.Theme == 0 && saved.Timing.Message == 7000 && saved.Play == Keys.F6, "new config wins over legacy");
                Check(migrated.SaveIntervals(new Intervals(3250)) && migrated.Rebind(migrated._stopKey, Keys.F7) == null, "update settings");
                migrated.CycleTheme();
            }

            using (var restored = new MainForm())
            {
                Check(restored._stopKey.Key == Keys.F7 && restored._playKey.Key == Keys.F6 && restored._intervals.Message == 3250 && _theme == 1, "all settings survive restart together");
            }

            Check(File.ReadAllText(themeFile) == "Theme=Snow" && File.ReadAllText(keysFile).Contains("Stop=F5") && File.ReadAllText(timingFile).Contains("MessageMs=7500"), "never update legacy files");
            File.WriteAllText(SettingsStore.ConfigPath, "[Appearance]\r\nTheme=Snow\r\n[Hotkeys]\r\nStop=F6\r\nPlay=F6\r\n[Timing]\r\nEnterMs=750\r\nMessageMs=2500");
            var recovered = SettingsStore.Load();
            Check(recovered.Stop == Keys.F6 && recovered.Play == Keys.None && recovered.Theme == 2 && recovered.Timing.Message == 2500, "conflicting keys do not reset unrelated settings");
            File.WriteAllText(SettingsStore.ConfigPath, "Stop=bad\r\nPlay=F8\r\nMessageMs=8300\r\nEnterMs=bad");
            recovered = SettingsStore.Load();
            Check(recovered.Stop == Keys.None && recovered.Play == Keys.F8 && recovered.Timing.Message == 7000, "clamp legacy high interval");
            File.WriteAllText(SettingsStore.ConfigPath, "Stop=F9\r\nMessageMs=1000\r\nEnterMs=760");
            recovered = SettingsStore.Load();
            Check(recovered.Play == Keys.None && recovered.Stop == Keys.F9 && recovered.Timing.Message == 1500, "clamp legacy low interval");
            File.WriteAllText(SettingsStore.ConfigPath, "MessageMs=2250\r\nEnterMs=4100");
            recovered = SettingsStore.Load();
            Check(recovered.Timing.Message == 2250, "ignore legacy Enter delay");
            Check(SettingsStore.Save(recovered.Stop, recovered.Play, recovered.Timing, recovered.Theme) &&
                !File.ReadAllText(SettingsStore.ConfigPath).Contains("EnterMs="), "remove legacy Enter delay on save");
            File.WriteAllText(SettingsStore.ConfigPath, "Stop=Delete\r\nPlay=None");
            using (var unbound = new MainForm())
            {
                Check(unbound.Handle != IntPtr.Zero && unbound._stopKey.Key == Keys.None && unbound._playKey.Key == Keys.None &&
                    ((FakeDesktop)unbound._desktop).Registered.Count == 0, "no registrations on restart with unbound keys");
            }
            File.WriteAllText(SettingsStore.ConfigPath, defaults);
            _theme = 0;
            ApplySkin();
        }

        private void SettingsCases()
        {
            Check(_stopKey.Key == Keys.F8 && _playKey.Key == Keys.F9, "hotkey defaults");
            Check(!HotkeyRules.Allowed(Keys.Enter) && !HotkeyRules.Allowed(Keys.Control | Keys.V) && !HotkeyRules.Allowed(Keys.ShiftKey), "reserved");
            Check(Rebind(_stopKey, Keys.F12) != null && _stopKey.Key == Keys.F8, "reserved key rejected");
            Check(Rebind(_stopKey, Keys.F9) == null && !_stopKey.Bound && _stopKey.Key == Keys.None &&
                _playKey.Bound && SettingsStore.Load().Stop == Keys.None, "conflict unbinds only edited action");
            Check(Rebind(_stopKey, Keys.F8) == null && Rebind(_stopKey, Keys.F11) == null &&
                !_stopKey.Bound && SettingsStore.Load().Stop == Keys.None, "occupied system shortcut unbinds");
            Keys custom = Keys.Shift | Keys.Control | Keys.F6;
            Check(Rebind(_stopKey, custom) == null, "rebind");
            Check(SettingsStore.Load().Stop == custom, "key reload");
            Check(Rebind(_stopKey, Keys.F8) == null, "restore key");
            foreach (int m in new[] { 0, 1499, 1500, 1501, 2000, 6999, 7000, 7001, int.MaxValue })
            {
                Check(new Intervals(m).Message == Math.Min(7000, Math.Max(1500, m)), "bounds " + m);
            }

            Check(SaveIntervals(new Intervals(6999)) && SettingsStore.Load().Timing.Message == 6999, "write & reload");
            File.WriteAllText(SettingsStore.ConfigPath, "MessageMs=oops\r\nEnterMs=-200");
            Check(SettingsStore.Load().Timing.Message == 3000, "bad configuration");
            SaveIntervals(Intervals.Defaults);
        }

        private void ThemeCases()
        {
            Check(_theme == 0 && File.Exists(SettingsStore.ConfigPath), "first launch uses dark");
            string before = File.ReadAllText(SettingsStore.ConfigPath);
            foreach (int expected in new[]
            {
                1,
                2,
                0
            })
            {
                _themeButton.PerformClick();
                Check(_theme == expected && SettingsStore.Load().Theme == expected, "theme saved immediately " + expected);
                Color surface = BackColor, editor = _editor.BackColor;
                _theme = -1;
                using (var reopened = new MainForm())
                {
                    Check(_theme == expected && reopened.BackColor == surface && reopened._editor.BackColor == editor, "restored before first paint " + expected);
                }
            }

            using (File.Open(SettingsStore.ConfigPath, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                _themeButton.PerformClick();
                Check(_theme == 1, "locked theme file allows session change");
            }

            Check(SettingsStore.Load().Theme == 0, "failed write preserves saved theme");
            foreach (string invalid in new[]
            {
                "",
                "Theme=Unknown",
                "Theme=Snow\r\nTheme=Cream"
            })
            {
                File.WriteAllText(SettingsStore.ConfigPath, invalid);
                Check(SettingsStore.Load().Theme == 0, "invalid theme falls back to dark");
            }

            _themeButton.PerformClick();
            Check(_theme == 2 && SettingsStore.Load().Theme == 2, "next selection repairs invalid theme");
            _themeButton.PerformClick();
            Check(before == File.ReadAllText(SettingsStore.ConfigPath), "theme leaves bindings and intervals intact");
        }

        private void PlaybackCases()
        {
            foreach (var p in new[]
            {
                new Intervals(1500),
                Intervals.Defaults,
                new Intervals(7000),
                new Intervals(1501)
            })
            {
                _intervals = p;
                Reset("甲\r\n乙");
                TogglePlayback();
                At(2999);
                Check(_log.Count == 0 && _editor.ReadOnly && !_editor.Enabled, "countdown");
                At(3000);
                Check(_session.Pending && _log.Count == 5, "first paste at 3000 ms");
                At(3499);
                Check(string.Join(",", _log) == "clip:甲,ctrl+,v+,v-,ctrl-", "paste order");
                At(3500);
                Check(_session.EnterHeld, "first Enter at 3500 ms");
                At(3619);
                Check(_session.EnterHeld && _session.Index == 0, "Enter hold");
                At(3620);
                At(2999 + p.Message);
                Check(!_session.EnterHeld && _session.Index == 1 && _log.Last() == "enter-", "Enter release");
                At(3000 + p.Message);
                Check(_session.Pending && _log[7] == "clip:乙", "full period " + p.Message);
                At(3499 + p.Message);
                Check(!_session.EnterHeld, "no early Enter");
                At(3500 + p.Message);
                Check(_session.EnterHeld, "second Enter");
                At(3620 + p.Message);
                Check(!_stopButton.Enabled && !_editor.ReadOnly && _session.Index == 2 && !_session.Active && !_playbackTimer.Enabled, "finish");
            }

            _intervals = Intervals.Defaults;
            Reset("甲\r\n乙");
            RunShortcut(_playKey.Id);
            Check(_session.Status.StartsWith("1.5 秒"), "shortcut countdown label");
            At(500);
            Check(_session.Status.StartsWith("1 秒"), "shortcut one second left");
            At(1499);
            Check(_session.Status.StartsWith("0.5 秒") && _log.Count == 0, "no early shortcut paste");
            At(1500);
            Check(_session.Pending && _log.Count == 5, "shortcut paste at 1500 ms");
            At(1999);
            Check(!_session.EnterHeld, "shortcut keeps full paste delay");
            At(2000);
            Check(_session.EnterHeld && _log.Count == 6, "shortcut Enter at 2000 ms");
            At(2120);
            RunShortcut(_playKey.Id);
            Check(_session.Paused && _session.Index == 1, "shortcut pauses immediately");
            RunShortcut(_playKey.Id);
            At(1499);
            Check(_log.Count == 7, "no early shortcut resume");
            At(1500);
            Check(_session.Pending && _log[7] == "clip:乙", "shortcut resumes next message at 1500 ms");
            StopAndReset();

            Reset("甲\r\n乙");
            RunShortcut(_playKey.Id);
            At(1500);
            Pause();
            Check(_session.Pending && _session.Paused && !_playbackTimer.Enabled && _stopButton.Enabled, "pause after paste");
            TogglePlayback();
            _foreground = IntPtr.Zero;
            At(3000);
            At(3100);
            Check(_session.Paused && _log.Count == 5, "reject missing window");
            _foreground = (IntPtr)11;
            RunShortcut(_playKey.Id);
            At(1499);
            Check(_log.Count == 5, "shortcut preserves pending draft during countdown");
            At(1500);
            Check(_session.EnterHeld && _log.Count == 6, "resume no duplicate paste");
            Pause();
            Check(_session.Index == 1 && _session.Paused && _log.Last() == "enter-", "pause during hold");
            RunShortcut(_stopKey.Id);
            Check(!_session.Active && _session.Index == 0 && !_stopButton.Enabled, "stop hotkey");
            Reset("甲\r\n乙");
            TogglePlayback();
            At(3000);
            At(3500);
            StopAndReset();
            Check(!_session.EnterHeld && _log.Last() == "enter-" && _session.Index == 0 && !_session.Pending, "stop during hold");
            Reset("甲");
            TogglePlayback();
            _modifier = 17;
            At(3000);
            At(3100);
            Check(_session.Paused && _log.Count == 0, "modifier");
            Reset("甲");
            TogglePlayback();
            _foreground = (IntPtr)901;
            At(3000);
            At(3500);
            Check(!_session.Paused && _session.EnterHeld && _session.PasteWindow == (IntPtr)901, "accept arbitrary foreground");
            Reset("甲");
            TogglePlayback();
            _foreground = Handle;
            At(3000);
            Check(_session.Paused && _log.Count == 0, "self target");
            Reset("甲");
            TogglePlayback();
            At(3000);
            _foreground = (IntPtr)22;
            At(3010);
            At(3500);
            At(3600);
            Check(_session.Paused && !_session.EnterHeld, "focus loss");
            Reset("甲");
            TogglePlayback();
            At(3000);
            At(3500);
            At(3620);
            TogglePlayback();
            Check(_session.Index == 0 && _session.Active, "replay");
            StopAndReset();
        }

        private void TransientInputCases()
        {
            IntPtr game = (IntPtr)11, other = (IntPtr)13;
            Reset("甲\r\n乙");
            TogglePlayback();
            At(3000);
            _foreground = IntPtr.Zero;
            At(3010);
            _foreground = other;
            At(3500);
            At(3515);
            Check(!_session.Paused && _session.Pending && _log.Count == 5, "hold draft through transient focus loss");
            _foreground = game;
            At(3530);
            Check(_session.EnterHeld && _log.Count == 6 && _log.Last() == "enter+", "resume draft once");
            _modifier = 16;
            At(3650);
            Check(!_session.EnterHeld && _log.Last() == "enter-", "modifier cannot block key up");
            _modifier = 0;
            int nextPaste = 3030 + _intervals.Message;
            At(nextPaste - 1);
            Check(_log.Count == 7, "delay next paste after recovery");
            _foreground = other;
            At(nextPaste);
            Check(!_session.Paused && _log.Count == 7, "ignore transient window between messages");
            _foreground = game;
            At(nextPaste + 15);
            Check(_session.PasteWindow == game && _log.Count == 12, "paste only after foreground returns");
            _modifier = 17;
            At(nextPaste + 515);
            Check(!_session.Paused && !_session.EnterHeld, "defer Enter with Ctrl down");
            _modifier = 0;
            At(nextPaste + 530);
            At(nextPaste + 650);
            Check(!_session.Active && _log.Count(x => x == "enter+") == 2, "recover final Enter");

            Reset("甲");
            TogglePlayback();
            _foreground = IntPtr.Zero;
            At(3000);
            _foreground = game;
            TestClipboard.Busy = true;
            try
            {
                At(3010);
                At(3020);
            }
            finally
            {
                TestClipboard.Busy = false;
            }
            Check(!_session.Paused && _log.Count == 0, "no key while clipboard busy");
            At(3030);
            At(3529);
            Check(_session.Pending && _log.Count == 5, "recovered paste starts full Enter delay");
            At(3530);
            At(3650);
            Check(!_session.Active && _log.Count == 7, "clipboard recovered without duplicate");

            Reset("甲");
            TogglePlayback();
            TestClipboard.AfterCopy = delegate { _foreground = other; };
            try
            {
                At(3000);
            }
            finally
            {
                TestClipboard.AfterCopy = null;
            }
            At(3020);
            Check(!_session.Paused && _log.Count == 1, "no paste into temporary window");
            _foreground = game;
            At(3030);
            Check(_session.Pending && _session.PasteWindow == game && _log.Count(x => x == "v+") == 1, "recover in original window");
            _foreground = other;
            At(3530);
            Pause();
            _foreground = game;
            At(3650);
            Check(_session.Paused && _session.Pending && !_log.Contains("enter+"), "manual pause cancels automatic recovery");
            StopAndReset();

            Reset("甲\r\n乙");
            TogglePlayback();
            At(3000);
            At(3500);
            At(3620);
            _foreground = other;
            nextPaste = 3000 + _intervals.Message;
            At(nextPaste - 15);
            At(nextPaste);
            Check(_session.Pending && _session.PasteWindow == other, "pre-confirmed window has no extra wait");
            StopAndReset();

            Reset("甲\r\n乙");
            TogglePlayback();
            At(3000);
            At(3500);
            At(3620);
            _foreground = other;
            At(nextPaste);
            Check(!_session.Pending && _log.Count == 7, "new window needs confirmation");
            At(nextPaste + 15);
            Check(_session.Pending && _session.PasteWindow == other, "confirm on next tick");
            StopAndReset();
        }

        private void TargetCases()
        {
            int nextPaste = 3000 + _intervals.Message;
            IntPtr a = (IntPtr)11, b = (IntPtr)13;
            Reset("甲\r\n乙");
            TogglePlayback();
            At(2900);
            _foreground = b;
            At(3000);
            Check(_session.Pending && _session.PasteWindow == b && _log.Count == 5, "follow foreground at countdown end");
            At(3500);
            At(3620);
            _foreground = a;
            At(4000);
            Check(!_session.Paused && _session.Index == 1 && _log.Count == 7, "no early paste on switch");
            At(nextPaste);
            Check(_session.Pending && _session.PasteWindow == a && _log[7] == "clip:乙", "follow new foreground on next paste");
            At(nextPaste + 500);
            At(nextPaste + 620);
            Check(!_session.Active && _session.Index == 2 && _log.Count(x => x == "enter+") == 2, "finish across windows");
            Reset("甲\r\n乙");
            TogglePlayback();
            At(3000);
            _foreground = b;
            At(3400);
            At(3500);
            At(3600);
            Check(_session.Paused && _session.Pending && _session.Index == 0 && !_log.Contains("enter+"), "no Enter in another window");
            TogglePlayback();
            At(2999);
            Check(_log.Count == 5, "resume still waits");
            At(3000);
            Check(_log.Count == 10 && _log[5] == "clip:甲" && _session.PasteWindow == b && !_session.EnterHeld, "paste current message in new window");
            At(3499);
            Check(!_session.EnterHeld, "fresh delay after switch");
            At(3500);
            At(3620);
            Check(_session.Index == 1 && _log.Count(x => x == "enter+") == 1, "send once after retry");
            Reset("甲");
            TogglePlayback();
            At(3000);
            _foreground = b;
            At(3500);
            At(3600);
            _foreground = a;
            TogglePlayback();
            At(3000);
            Check(_session.EnterHeld && _log.Count(x => x == "ctrl+") == 1, "same draft no duplicate");
            Reset("甲");
            TogglePlayback();
            _foreground = IntPtr.Zero;
            At(3000);
            At(3100);
            Check(_session.Paused && _log.Count == 0, "no foreground");
            Reset("甲");
            TogglePlayback();
            TestClipboard.AfterCopy = delegate
            {
                _foreground = b;
            };
            try
            {
                At(3000);
            }
            finally
            {
                TestClipboard.AfterCopy = null;
            }

            At(3100);
            Check(_session.Paused && !_session.Pending && _log.SequenceEqual(new[] { "clip:甲" }), "lost focus before paste");
            Reset("甲");
            TogglePlayback();
            At(3000);
            _foreground = Handle;
            At(3500);
            Check(_session.Paused && _session.Pending && !_log.Contains("enter+"), "no Enter into self");
            Reset("甲\r\n乙");
            TogglePlayback();
            At(3000);
            At(3500);
            _foreground = b;
            At(3510);
            Check(!_session.EnterHeld && _log.Last() == "enter-" && _session.Index == 1, "always release Enter on focus loss");
            At(nextPaste);
            Check(!_session.Paused && _session.Pending && _session.PasteWindow == b && _log[7] == "clip:乙", "continue after Enter in other window");
            Reset("甲\r\n乙");
            TogglePlayback();
            At(3000);
            At(3500);
            At(3620);
            _foreground = Handle;
            At(nextPaste);
            Check(_session.Paused && _session.Index == 1 && !_log.Contains("clip:乙"), "do not paste into self mid-session");
            StopAndReset();
        }

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hwnd, int cmd);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr dc, IntPtr handle);

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetTextFace(IntPtr dc, int length, System.Text.StringBuilder name);

        private string EditorTypeface()
        {
            // WM_GETFONT 返回请求的字体。将它选入 DC 后再检查 GDI 实际匹配到的字体。
            var font = SendMessage(_editor.Handle, 0x31, IntPtr.Zero, IntPtr.Zero);
            using (var graphics = _editor.CreateGraphics())
            {
                IntPtr dc = graphics.GetHdc();
                IntPtr previous = SelectObject(dc, font);
                try
                {
                    var face = new System.Text.StringBuilder(64);
                    GetTextFace(dc, face.Capacity, face);
                    return face.ToString();
                }
                finally
                {
                    SelectObject(dc, previous);
                    graphics.ReleaseHdc(dc);
                }
            }
        }

        private void SimulateDpi(int dpi)
        {
            // 在离屏测试窗口上投递建议矩形，不修改桌面或显示器设置。
            var rect = new[] { Left, Top, Left + 480 * dpi / 96, Top + 300 * dpi / 96 };
            IntPtr pointer = Marshal.AllocHGlobal(4 * sizeof(int));
            try
            {
                Marshal.Copy(rect, 0, pointer, rect.Length);
                SendMessage(Handle, WM_DPICHANGED, (IntPtr)((dpi << 16) | dpi), pointer);
            }
            finally
            {
                Marshal.FreeHGlobal(pointer);
            }
        }

        private void DisplayCases()
        {
            const string expectedFace = "PetitBuy UI";
            Check(!RuntimeSupport.SupportsRelease(461814), "4.7.2 needs an upgrade");
            Check(RuntimeSupport.SupportsRelease(528040), "earliest 4.8 release");
            Check(RuntimeSupport.SupportsRelease(533320), "4.8.1 accepted");
            Check(!File.Exists(Application.ExecutablePath + ".config"), "no external runtime configuration");
            Check(Directory.GetFiles(Application.StartupPath, "*.ttf").Length == 0, "no external fonts");
            Check(typeof(Typeface).Assembly.GetManifestResourceNames().Contains("PetitBuy.PetitBuyUI.ttf"), "font resource embedded");
            using (var font = Typeface.Create(15, GraphicsUnit.Pixel))
            {
                Check(font.FontFamily.GetName(1033) == expectedFace && font.Style == FontStyle.Regular, "GDI+ drawing font");
            }

            const string text = "第一段\r\n第二段";
            Reset(text);
            _editor.Select(5, 2);
            int initialDpi = ReadWindowDpi();
            var original = Bounds;
            int initialRow = _editor.RowHeight;
            int initialLayout = _layoutDpi;
            Size area = Screen.FromPoint(Location).WorkingArea.Size;
            Console.WriteLine("Work area {0}, window {1}, row {2}, DPI {3}", area, original, initialRow, initialDpi);
            Check(FitDpi(240, new Size(1920, 1080)) == 240, "full 250% scale on large desktop");
            Check(FitDpi(240, new Size(1024, 728)) == 196 && FitDpi(240, new Size(1366, 720)) == 216,
                "fit both dimensions on small desktops");
            IntPtr hand = LoadCursor(IntPtr.Zero, (IntPtr)32649);
            Check(hand != IntPtr.Zero && _playButton.Cursor.Handle == hand && _settingsButton.Cursor.Handle == hand
                && _scrollRail.Cursor.Handle == hand && LinkCursor.Handle == hand, "system hand cursor");
            Check(_editor.Cursor.Handle == Cursors.IBeam.Handle && _statusLabel.Cursor.Handle == Cursors.Arrow.Handle,
                "text and label keep system cursors");
            Check(_windowDpi == initialDpi && Size == WindowSize, "DPI on startup");
            try
            {
                foreach (int dpi in new[] { 96, 120, 144, 192, 240, 96 })
                {
                    SimulateDpi(dpi);
                    string face = EditorTypeface();
                    Check(face == expectedFace, "GDI editor font at " + dpi + " DPI: " + face);
                    int layout = FitDpi(dpi, area);
                    Check(_windowDpi == dpi && Width == 5 * layout && Height == (int)Math.Round(300.0 * layout / 96)
                        && Width <= area.Width && Height <= area.Height, "size at " + dpi + ": " + Bounds);
                    Check(Math.Abs(_editor.RowHeight - initialRow * layout / (double)initialLayout) <= 3, "row height at " + dpi);
                    int nativeHeight = _editor.GetPositionFromCharIndex(5).Y - _editor.GetPositionFromCharIndex(0).Y;
                    Check(_editor.RowHeight == nativeHeight, "GDI and EDIT row height at " + dpi + ": " + _editor.RowHeight + "/" + nativeHeight);
                    Check(_editor.Text == text && _editor.SelectionStart == 5 && _editor.SelectionLength == 2, "selection at " + dpi);
                    Check(_settingsPanel.Bounds == ClientRectangle && _playButton.Right < Width &&
                        _editor.Bottom < _playButton.Top, "layout at " + dpi);
                }

                TogglePlayback();
                Pause();
                _session.Seek(1);
                SimulateDpi(144);
                Check(_session.Paused && _session.Index == 1 && _editor.ReadOnly && _log.Count == 0, "preserve paused playback on DPI change");
            }
            finally
            {
                StopAndReset();
                SimulateDpi(initialDpi);
                Reset("");
            }

            Check(Bounds == original && _editor.RowHeight == initialRow, "DPI round trip " + Bounds + ", row " + _editor.RowHeight);
        }

        private void MinimizeCases()
        {
            Reset("第一段\r\n第二段");
            foreach (int kind in new[]
            {
                0,
                1
            })
            {
                IntPtr icon = SendMessage(Handle, 0x7F, (IntPtr)kind, IntPtr.Zero); // WM_GETICON
                Check(icon != IntPtr.Zero, "window icon " + kind);
                if (icon != IntPtr.Zero)
                {
                    using (var bitmap = System.Drawing.Icon.FromHandle(icon).ToBitmap())
                    {
                        Check(bitmap.GetPixel(0, 0).A == 0 && bitmap.GetPixel(bitmap.Width / 2, bitmap.Height / 2).A > 200, "icon alpha " + kind);
                    }
                }
            }

            int style = GetWindowLong(Handle, GWL_STYLE);
            int native = WS_CAPTION | WS_SYSMENU | WS_MINIMIZEBOX;
            Check((style & native) == native && (style & WS_MAXIMIZEBOX) == 0, "native minimize without maximize");
            var original = Bounds;
            var originalBox = _editor.Bounds;
            var originalMini = _minimizeButton.Bounds;
            var originalHandle = Handle;
            Check(Size == ClientSize && Size == WindowSize && Region != null, "no system title bar space");
            var pt = PointToScreen(new Point(Width / 2, _minimizeButton.Top + _minimizeButton.Height / 2));
            Check(SendMessage(Handle, 0x84, IntPtr.Zero, (IntPtr)((pt.X & 65535) | (pt.Y << 16))) == (IntPtr)1, "custom title receives mouse");
            TogglePlayback();
            _session.Seek(1);
            ShowPosition(false);
            for (int k = 0; k < 3; k++)
            {
                _minimizeButton.PerformClick();
                Check((GetWindowLong(Handle, GWL_STYLE) & native) == native, "minimize keeps native styles");
                Check(WindowState == FormWindowState.Minimized && Visible, "minimized instead of hidden");
                if (k == 0)
                {
                    Wait(230);
                }

                ShowWindow(Handle, 4); // SW_SHOWNOACTIVATE
                Wait(k == 0 ? 240 : 35);
                Check(WindowState == FormWindowState.Normal && Handle == originalHandle, "restore same window");
                Check(Bounds == original && ClientSize == Size && _editor.Bounds == originalBox && _minimizeButton.Bounds == originalMini, "restore layout " + Bounds);
                Check(_session.Active && _session.Paused == (k == 1) && _playbackTimer.Enabled != _session.Paused && _session.Index == 1 && _editor.Text == "第一段\r\n第二段" && _log.Count == 0, "minimize preserves playback");
                if (k == 0)
                {
                    Pause();
                }

                if (k == 1)
                {
                    TogglePlayback();
                }
            }

            StopAndReset();
        }

        private void UiCases()
        {
            Reset(string.Join("\r\n", Enumerable.Range(1, 45).Select(x => x % 2 == 1 ? new string ('中', 47) : "短句")));
            TogglePlayback();
            _playbackTimer.Stop();
            for (int index = 0; index < _session.Document.Messages.Length; index++)
            {
                _session.Seek(index);
                ShowPosition(false);
                int a = _editor.GetLineFromCharIndex(_session.Document.Offsets[_session.Index]), b = _editor.GetLineFromCharIndex(_session.Document.Offsets[_session.Index] + _session.Document.Messages[_session.Index].Length - 1);
                double center = (a + b + 1) * _editor.RowHeight * .5 - _editor.Height * .5;
                double goal = Math.Min(ReadLineInfo(_editor.Handle, 0xBA) * _editor.RowHeight - _editor.Height, Math.Max(0, center));
                Check(Math.Abs(_scrollRail.FirstRow * _editor.RowHeight + _scrollRail.PixelOffset - goal) <= 1, "center " + _session.Index);
            }

            _session.Seek(5);
            ShowPosition(false);
            int before = _scrollRail.FirstRow * _editor.RowHeight + _scrollRail.PixelOffset;
            _session.Seek(7);
            ShowPosition();
            Wait(115);
            int middle = _scrollRail.FirstRow * _editor.RowHeight + _scrollRail.PixelOffset;
            Wait(390);
            Check(before < middle && middle < _scrollRail.FirstRow * _editor.RowHeight + _scrollRail.PixelOffset, "smooth follow");
            MarkSent();
            Wait(70);
            _scrollRail.Scroll(-3);
            int row = _scrollRail.FirstRow;
            Wait(410);
            Check(_scrollRail.FirstRow == row, "wheel takes over");
            for (int n = 0; n < 3; n++)
            {
                _theme = n;
                ApplySkin();
                Wait(40);
                using (var image = Snapshot())
                {
                    Check(image.Width == Width && image.Height == Height, "skin " + _theme);
                }

                _settingsPanel.OpenPanel();
                Wait(285);
                Check(_settingsPanel.Visible, "settings open");
                _settingsPanel.Dismiss();
                Wait(150);
                Check(!_settingsPanel.Visible, "settings close");
            }

            StopAndReset();
            Wait(80);
            Check(_scrollRail.FirstRow == 0 && _scrollRail.PixelOffset == 0 && !_editor.ReadOnly, "editor restored");
        }

        private static void Mouse(Control ctl, string action, MouseButtons button, int x, int y)
        {
            var m = ctl.GetType().GetMethod(action, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            m.Invoke(ctl, new object[] { new MouseEventArgs(button, 1, x, y, 0) });
        }

        private void PopupRow(MouseButtons button, int x, int y, int endX, int endY)
        {
            Mouse(_settingsPanel, "OnMouseDown", button, (int)(x * UiScale), (int)(y * UiScale));
            Mouse(_settingsPanel, "OnMouseUp", button, (int)(endX * UiScale), (int)(endY * UiScale));
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern int GetGuiResources(IntPtr h, int mode);

        private void ExtendedCases()
        {
            Reset("测试文本\r\n第二段");
            SaveIntervals(new Intervals(6500));
            Rebind(_stopKey, Keys.F5);
            Rebind(_playKey, Keys.F6);
            _settingsPanel.OpenPanel();
            Wait(280);
            PopupRow(MouseButtons.Right, 210, 68, 210, 97);
            Check(_intervals.Message == 6500, "right release outside");
            PopupRow(MouseButtons.Right, 210, 68, 210, 68);
            Check(_intervals.Message == 3000, "reset message");
            PopupRow(MouseButtons.Left, 295, 97, 295, 97);
            Check(!_settingsPanel.NumberKey(Keys.D1), "no Enter delay editor");
            PopupRow(MouseButtons.Right, 200, 136, 200, 136);
            Check(_stopKey.Key == Keys.F8, "reset stop");
            PopupRow(MouseButtons.Right, 200, 176, 200, 176);
            Check(_playKey.Key == Keys.F9, "reset play");
            PopupRow(MouseButtons.Left, 200, 176, 200, 176);
            int oldPlayId = _playKey.Id;
            var del = Message.Create(Handle, 0x100, (IntPtr)Keys.Delete, IntPtr.Zero);
            Check(ProcessCmdKey(ref del, Keys.Delete) && !((FakeDesktop)_desktop).Registered.Contains(oldPlayId) &&
                !_settingsPanel.Listening && !_playKey.Bound && _playKey.Key == Keys.None &&
                SettingsStore.Load().Play == Keys.None, "Del unbinds play");
            RunShortcut(oldPlayId);
            Check(!_session.Active && !_statusLabel.Text.Contains("未绑定"), "unbound key ignores queued hotkey");
            Check(Rebind(_stopKey, Keys.None) == null && SettingsStore.Load().Stop == Keys.None &&
                SettingsStore.Load().Play == Keys.None, "both unbound survive reload");
            PopupRow(MouseButtons.Right, 200, 136, 200, 136);
            PopupRow(MouseButtons.Right, 200, 176, 200, 176);
            Check(_stopKey.Bound && _playKey.Bound && _stopKey.Key == Keys.F8 && _playKey.Key == Keys.F9,
                "right click restores both unbound keys");
            PopupRow(MouseButtons.Left, 170, 68, 255, 68);
            Check(_intervals.Message == 7000, "slider message");
            PopupRow(MouseButtons.Left, 255, 97, 139, 97);
            Check(_intervals.Message == 7000, "no Enter delay slider");
            PopupRow(MouseButtons.Left, 170, 68, 139, 68);
            Check(_intervals.Message == 1500, "slider clamp");
            _settingsPanel.Dismiss();
            Wait(165);
            SaveIntervals(Intervals.Defaults);
            using (var locked = File.Open(SettingsStore.ConfigPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Check(!SaveIntervals(new Intervals(6900)) && _intervals.Message == 3000, "locked timing config");
            }

            using (var locked = File.Open(SettingsStore.ConfigPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Check(Rebind(_stopKey, Keys.F5) != null && _stopKey.Key == Keys.F8, "locked hotkey config");
                Check(Rebind(_stopKey, Keys.None) != null && _stopKey.Bound && _stopKey.Key == Keys.F8, "failed save keeps key bound");
            }

            Reset("首段\r\n次段\r\n末段");
            TogglePlayback();
            At(3000);
            int x = (int)(Width - 150 * UiScale), y = (int)(Height - 16 * UiScale);
            OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, x, y, 0));
            OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, x, y, 0));
            Check(_session.Paused && _session.Index == 2 && _session.ClearDraft && !_session.Pending, "seek after paste");
            TogglePlayback();
            At(3000);
            Check(_log.Contains("clip:末段") && !_log.Contains("enter+"), "seek paste before enter");
            StopAndReset();
            Reset(string.Join("\r\n", Enumerable.Range(1, 1200).Select(n => "第" + n + "段，离开谷地的火红辣椒，笃定又孤独。")));
            Check(_session.Document.Messages.Length == 1200, "large import");
            TogglePlayback();
            _playbackTimer.Stop();
            IntPtr process = Process.GetCurrentProcess().Handle;
            int gdi = GetGuiResources(process, 0), user = GetGuiResources(process, 1);
            for (int k = 0; k < 100; k++)
            {
                _session.Seek((k * 97) % _session.Document.Messages.Length);
                ShowPosition(false);
                _theme = k % 3;
                ApplySkin();
                using (var frame = Snapshot())
                {
                }

                Application.DoEvents();
            }

            GC.Collect();
            GC.WaitForPendingFinalizers();
            Wait(90);
            int dg = GetGuiResources(process, 0) - gdi, du = GetGuiResources(process, 1) - user;
            Console.WriteLine("100 theme and seek cycles: GDI delta=" + dg + " USER delta=" + du);
            Check(dg < 25 && du < 25, "resource growth");
            StopAndReset();
            _theme = 0;
            ApplySkin();
            Reset("甲\r\n乙");
            TogglePlayback();
            At(3000);
            At(3500);
            _acceptedCount = 0;
            try
            {
                OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, x, y, 0));
                Check(!_session.EnterHeld && _session.Paused && _session.Index == 1 && _log.Last() == "enter-",
                    "seek retries release and keeps progress");
                OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, x, y, 0));
            }
            catch (Exception)
            {
                Check(false, "seek on release failure threw");
                End("test");
            }

            StopAndReset();
        }

        private void DocumentCases()
        {
            var document = new MessageDocument("甲 \r\n\r\n甲\n 乙   \r😀");
            Check(document.Messages.SequenceEqual(new[] { "甲", "甲", " 乙", "😀" }), "duplicate and empty rows");
            Check(document.Offsets.SequenceEqual(new[] { 0, 6, 8, 14 }), "UTF-16 offsets with mixed line endings");
            Check(new MessageDocument("  \r\n \t\n").Messages.Length == 0, "no whitespace-only messages");
            Check(KeyboardInput.NativeSize == 40, "x64 INPUT size");
        }

        private void ReentrancyCases()
        {
            Reset("甲");
            TogglePlayback();
            TestClipboard.AfterCopy = delegate
            {
                StopAndReset();
                TogglePlayback();
            };
            try
            {
                At(3000);
            }
            finally
            {
                TestClipboard.AfterCopy = null;
            }

            Check(_session.CountingDown && _log.SequenceEqual(new[] { "clip:甲" }), "restart cancels in-flight paste");
            StopAndReset();
            Reset("乙");
            TogglePlayback();
            TestClipboard.AfterCopy = delegate
            {
                Pause();
            };
            try
            {
                At(3000);
            }
            finally
            {
                TestClipboard.AfterCopy = null;
            }

            Check(_session.Paused && _log.SequenceEqual(new[] { "clip:乙" }), "pause cancels in-flight paste");
            StopAndReset();
            Reset("丁");
            TogglePlayback();
            TestClipboard.AfterCopy = delegate
            {
                _modifier = 16;
            };
            try
            {
                At(3000);
            }
            finally
            {
                TestClipboard.AfterCopy = null;
                _modifier = 0;
            }

            Check(!_session.Paused && _log.SequenceEqual(new[] { "clip:丁" }), "modifier defers paste during clipboard write");
            At(3100);
            Check(_session.Pending && _log.Count(x => x == "v+") == 1, "retry after modifier release");
            StopAndReset();
            Reset("丙");
            TogglePlayback();
            TestClipboard.AfterCopy = delegate
            {
                Tick();
            };
            try
            {
                At(3000);
            }
            finally
            {
                TestClipboard.AfterCopy = null;
            }

            Check(_session.Pending && _log.Count == 5, "nested tick pastes once");
            StopAndReset();
        }

        private void AutoPauseCases()
        {
            const string text = "甲\r\n乙\r\n丙";
            Reset(text);
            TogglePlayback();
            At(1000);
            OnActivated(EventArgs.Empty);
            Check(_session.Paused && !_playbackTimer.Enabled && _log.Count == 0, "activate pauses countdown immediately");
            TogglePlayback();
            At(3000);
            OnActivated(EventArgs.Empty);
            At(4000);
            Check(_session.Paused && _session.Pending && _log.Count == 5, "activate before Enter keeps draft");
            TogglePlayback();
            At(3000);
            OnActivated(EventArgs.Empty);
            Check(_session.Paused && _session.Index == 1 && _log.Count == 7 && _log.Last() == "enter-",
                "activate during Enter releases once");

            TogglePlayback();
            At(3000);
            _settingsButton.PerformClick();
            At(5500);
            Check(_settingsPanel.Visible && _session.Paused && _session.Pending && _session.Index == 1 &&
                !_playbackTimer.Enabled && _log.Count == 12, "open settings without activation pauses immediately");
            _settingsPanel.Dismiss();
            Wait(160);
            Check(_session.Paused && !_settingsPanel.Visible && !_playbackTimer.Enabled, "dismiss does not resume");
            _stopButton.PerformClick();
            Check(!_session.Active && _session.Index == 0 && !_session.Sent.Any(x => x) && !_session.Pending &&
                !_stopButton.Enabled && !_playbackTimer.Enabled && _scrollRail.Progress == 0, "stop resets playback");
            Check(_editor.Enabled && !_editor.ReadOnly && _editor.Text == text && _statusLabel.Text == "共 3 段" &&
                _playButton.Enabled && _scrollRail.FirstRow == 0, "stop returns to ready editor");
            RunShortcut(_playKey.Id);
            Check(_session.CountingDown && _session.Status.Contains("清空输入框"), "warn about discarded draft on next start");
            At(1500);
            Check(_log.LastIndexOf("clip:甲") == _log.Count - 5, "manual stop restarts from first message");
            RunShortcut(_stopKey.Id);
            Check(_statusLabel.Text == "共 3 段" && _editor.Enabled && !_editor.ReadOnly, "stop shortcut returns to editor");

            Reset(text);
            TogglePlayback();
            TestClipboard.AfterCopy = delegate { OnActivated(EventArgs.Empty); };
            try
            {
                At(3000);
            }
            finally
            {
                TestClipboard.AfterCopy = null;
            }

            Check(_session.Paused && _log.SequenceEqual(new[] { "clip:甲" }), "activation cancels in-flight paste");
            _settingsPanel.OpenPanel();
            Wait(280);
            PopupRow(MouseButtons.Left, 295, 68, 295, 68);
            foreach (Keys digit in new[] { Keys.D4, Keys.D0, Keys.D0, Keys.D0 })
            {
                _settingsPanel.NumberKey(digit);
            }

            using (var locked = File.Open(SettingsStore.ConfigPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                RunShortcut(_playKey.Id);
                Check(_settingsPanel.Visible && _session.Paused && !_playbackTimer.Enabled,
                    "failed settings save prevents hotkey resume");
            }

            _settingsPanel.Dismiss();
            Wait(160);
            StopAndReset();
        }

        private void FaultCases()
        {
            for (int n = 0; n < 4; n++)
            {
                Reset("甲\r\n乙");
                TogglePlayback();
                _acceptedCount = n;
                At(3000);

                Check(!_log.Contains("ctrl+") || _log.Contains("ctrl-"), "incomplete Ctrl release " + n);
                Check(!_log.Contains("v+") || _log.Contains("v-"), "incomplete V release " + n);
                Check(!_log.Contains("enter+") && !_playbackTimer.Enabled && _session.Paused,
                    "pause without Enter after incomplete paste " + n);
            }

            Reset("甲\r\n乙");
            TogglePlayback();
            At(3000);
            At(3500);
            _acceptedCount = 0;
            try
            {
                Pause();
                Check(!_session.EnterHeld, "release failure handled");
            }
            catch (Exception ex)
            {
                Check(false, "unhandled error from Pause: " + ex.Message);
                End(ex.Message);
            }

            Check(_log.Last() == "enter-" && _session.Paused && _session.Index == 1, "retry Enter release on pause");
            Reset("甲");
            TogglePlayback();
            At(3000);
            At(3500);
            _rejectReleases = 1;
            StopAndReset();
            Check(_log.Last() == "enter-" && !_session.EnterHeld, "retry Enter release on stop");
            Reset("甲");
            TogglePlayback();
            At(3000);
            At(3500);
            _rejectReleases = 4;
            Pause();
            Check(!_playbackTimer.Enabled && _session.Paused && _session.EnterHeld &&
                _statusLabel.Text.Contains("手动松开回车"), "persistent Enter failure");
            TogglePlayback();
            Check(_session.Paused && !_playbackTimer.Enabled && _log.Count == 6, "failed key release blocks resume");
            TogglePlayback();
            Check(!_session.Active && !_playbackTimer.Enabled && _log.Count == 7 && _log.Last() == "enter-" &&
                _session.Index == 1, "retry releases only and completes last message");

            Reset("甲\r\n乙");
            TogglePlayback();
            At(3000);
            _acceptedCount = 0;
            At(3500);
            Check(_session.Paused && _session.Pending && !_session.EnterHeld && _log.Count == 5, "blocked Enter keeps draft");
            TogglePlayback();
            At(3000);
            At(3120);
            Check(_session.Index == 1 && _log.Count == 7, "retry Enter without duplicate paste");
            foreach (int blocked in new[]
            {
                1,
                2,
                4
            })
            {
                Reset("甲");
                TogglePlayback();
                _acceptedCount = 2;
                _rejectReleases = blocked;
                At(3000);

                Check(_log.Count(x => x == "v+") == 1 && !_log.Contains("enter+") && _session.Paused, "no repeated paste " + blocked);
                Check(_log.Contains("ctrl-") == (blocked < 4), "independent Ctrl release " + blocked);
                Check(_statusLabel.Text.Contains("手动松开") == (blocked >= 2), "warn on stuck keys " + blocked);
            }

            _rejectReleases = 0;
            Reset("甲\r\n乙");
            TogglePlayback();
            At(3000);
            At(3500);
            At(3620);
            TestClipboard.Busy = true;
            try
            {
                At(3000 + _intervals.Message);
                At(3100 + _intervals.Message);
            }
            catch (Exception ex)
            {
                End(ex.Message);
            }
            finally
            {
                TestClipboard.Busy = false;
            }

            Check(_session.Paused && _session.Active && _session.Sent[0] && !_session.Sent[1] && !_playbackTimer.Enabled, "clipboard busy keeps progress");
            _foreground = (IntPtr)901;
            TogglePlayback();
            Check(_session.Index == 1, "lost position after busy clipboard");
            At(3000);
            Check(_log.LastIndexOf("clip:乙") == _log.Count - 5, "resuming repeats sent text");
            Check(_session.PasteWindow == _foreground && _session.Pending, "busy clipboard resume in different foreground");
            StopAndReset();
        }

        public static int TestAll()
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
                    f.Wait(60);
                    foreach (Action test in new Action[]
                    {
                        f.DocumentCases,
                        f.ConfigCases,
                        f.InputCases,
                        f.EditorUndoCases,
                        f.EmojiCases,
                        f.ImeCases,
                        f.SettingsCases,
                        f.ThemeCases,
                        f.PlaybackCases,
                        f.TargetCases,
                        f.TransientInputCases,
                        f.DisplayCases,
                        f.MinimizeCases,
                        f.UiCases,
                        f.ExtendedCases,
                        f.ReentrancyCases,
                        f.AutoPauseCases,
                        f.FaultCases
                    })
                    {
                        int old = _checks, err = _failed;
                        try
                        {
                            test();
                        }
                        catch (Exception ex)
                        {
                            _failed++;
                            Console.WriteLine(ex);
                        }

                        Console.WriteLine(test.Method.Name + " checks=" + (_checks - old) + " failures=" + (_failed - err));
                    }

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

    class PetitBuyTests
    {
        [STAThread]
        public static int Main()
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            return MainForm.TestAll();
        }
    }
}
