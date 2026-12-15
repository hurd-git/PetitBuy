using System;
using System.Runtime.InteropServices;

namespace PetitBuy
{
    internal enum PlaybackMode
    {
        Idle,
        Countdown,
        Playing,
        Paused
    }

    // 仅在 UI 线程推进会话。窗体驱动 Tick 并刷新显示，发送顺序和时间由会话维护。
    // 暂停保留段号和草稿，停止清零，自然结束保留完成进度。三者共用按键释放逻辑。
    internal sealed class PlaybackSession
    {
        private const int ButtonCountdownMs = 3000;
        private const int ShortcutCountdownMs = 1500;
        private const int EnterDelayMs = 500;
        private const int EnterHoldMs = 120;
        // 仅在预定输入时点仍受阻时限时复核，正常发送不预留额外等待。
        private const int RetryLimitMs = 100;
        private readonly IDesktop _desktop;
        private readonly IPlaybackClock _clock;
        private readonly KeyboardSender _keyboard;
        private long _nextPasteAt, _enterAt;
        private long _retryUntil;
        private IntPtr _lastWindow, _previousForeground, _retryWindow;
        // -1 表示没有待提交的粘贴。拖动进度只改变 Index，保留草稿段号以提示用户清空输入框。
        private int _draftIndex = -1;
        private bool _checkInputOnStart;
        private int _countdownStepMs, _lastCountdownMs;
        private bool _inTick;
        private int _generation;
        public MessageDocument Document { get; private set; }
        public bool[] Sent { get; private set; }
        public int Index { get; private set; }
        public PlaybackMode Mode { get; private set; }

        public bool Active
        {
            get
            {
                return Mode != PlaybackMode.Idle;
            }
        }

        public bool Paused
        {
            get
            {
                return Mode == PlaybackMode.Paused;
            }
        }

        public bool CountingDown
        {
            get
            {
                return Mode == PlaybackMode.Countdown;
            }
        }

        public bool EnterHeld { get; private set; }

        public bool Pending
        {
            get
            {
                return Active && _draftIndex == Index;
            }
        }

        public bool ClearDraft
        {
            get
            {
                return _draftIndex >= 0 && !Pending;
            }
        }

        public IntPtr PasteWindow { get; private set; }
        public string Status { get; private set; }

        private string ReadyStatus
        {
            get { return "共 " + Sent.Length + " 段"; }
        }

        public PlaybackSession(IDesktop desktop, IPlaybackClock clock)
        {
            _desktop = desktop;
            _clock = clock;
            _keyboard = new KeyboardSender(desktop);
            Load("");
        }

        public void Load(string text)
        {
            if (Active)
            {
                throw new InvalidOperationException("播放中不能替换文案。");
            }

            Document = new MessageDocument(text);
            Sent = new bool[Document.Messages.Length];
            Index = 0;
            Status = ReadyStatus;
        }

        public void Start(bool fromShortcut)
        {
            if (Sent.Length == 0 || (Active && !Paused))
            {
                return;
            }

            // 上一次只发出了按下事件时，继续前只补松键，不重发回车或重复粘贴。
            if (EnterHeld && (!FinishEnter() || !Active))
            {
                return;
            }

            if (!Active)
            {
                Array.Clear(Sent, 0, Sent.Length);
                Index = 0;
            }

            _generation++;
            Mode = PlaybackMode.Countdown;
            _lastCountdownMs = 0;
            _countdownStepMs = fromShortcut ? 500 : 1000;
            _nextPasteAt = _enterAt = fromShortcut ? ShortcutCountdownMs : ButtonCountdownMs;
            _lastWindow = _previousForeground = IntPtr.Zero;
            ClearWait();
            _clock.Restart();
            UpdateCountdown(0);
        }

        private void UpdateCountdown(long now)
        {
            int remaining = (int)(_nextPasteAt - now);
            int displayMs = ((remaining + _countdownStepMs - 1) / _countdownStepMs) * _countdownStepMs;
            if (_lastCountdownMs == displayMs)
            {
                return;
            }

            _lastCountdownMs = displayMs;
            string seconds = (displayMs / 1000.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
            Status = seconds + (ClearDraft || _checkInputOnStart ? " 秒 · 请清空输入框" : " 秒后开始 · 切到目标窗口");
        }

        public void Seek(int index)
        {
            if (index < 0 || index >= Sent.Length)
            {
                throw new ArgumentOutOfRangeException("index");
            }

            if (EnterHeld)
            {
                throw new InvalidOperationException("请先释放回车。");
            }

            if (!Active)
            {
                Array.Clear(Sent, 0, Sent.Length);
                Mode = PlaybackMode.Paused;
            }

            Index = index;
            Status = "待发 " + (Index + 1) + " / " + Sent.Length + (ClearDraft ? " · 先清空游戏输入框" : Pending ? " · 已粘贴" : "");
        }

        public void Pause(string reason = null)
        {
            if (!Active || Paused)
            {
                return;
            }

            Mode = PlaybackMode.Paused;
            if (EnterHeld && !FinishEnter())
            {
                return;
            }

            if (Active)
            {
                string detail = ClearDraft ? " · 请清空输入框" : Pending ? " · 已粘贴" : "";
                Status = string.IsNullOrEmpty(reason)
                    ? "已暂停   " + Index + " / " + Sent.Length + detail
                    : "已暂停 · " + reason;
            }
        }

        public void Reset()
        {
            // 停止只恢复本地编辑状态，不碰外部窗口。若仍有草稿，下次倒计时再提醒。
            _checkInputOnStart |= _draftIndex >= 0 && !EnterHeld;
            End(ReadyStatus);
            Index = 0;
            Array.Clear(Sent, 0, Sent.Length);
        }

        public void End(string reason)
        {
            _generation++;
            // Never repeat a key-down while cleaning up an incomplete action.
            if (EnterHeld && !_keyboard.TryRelease(KeyboardInput.Enter(true)))
            {
                reason = "请手动松开回车";
            }

            EnterHeld = false;
            Status = reason;
            Mode = PlaybackMode.Idle;
            _draftIndex = -1;
            PasteWindow = IntPtr.Zero;
        }

        private bool FinishEnter()
        {
            if (!_keyboard.TryRelease(KeyboardInput.Enter(true)))
            {
                // 未能确认松键前锁住段号。暂停和继续都不能再次按下回车。
                Mode = PlaybackMode.Paused;
                Status = "已暂停 · 请手动松开回车";
                return false;
            }

            EnterHeld = false;
            MarkSent();
            return true;
        }

        // 回车抬起后推进一次。Sent 仅记录按键执行进度，程序无法确认游戏是否收到消息。
        internal void MarkSent()
        {
            Sent[Index++] = true;
            _lastWindow = PasteWindow;
            _draftIndex = -1;
            PasteWindow = IntPtr.Zero;
            if (Index == Sent.Length)
            {
                End("已完成   " + Index + " / " + Sent.Length);
                return;
            }

            Status = "待发 " + (Index + 1) + " / " + Sent.Length;
        }

        public void Tick(IntPtr ownWindow, Intervals timing)
        {
            if (_inTick || !Active || Paused)
            {
                return;
            }

            _inTick = true;
            try
            {
                Advance(ownWindow, timing);
            }
            catch (InvalidOperationException ex)
            {
                // 系统拒绝模拟按键时保留进度，尤其要保留已粘贴但未按下回车的草稿。
                Pause(ex.Message);
            }
            finally
            {
                _inTick = false;
            }
        }

        private void Advance(IntPtr ownWindow, Intervals timing)
        {
            long now = _clock.ElapsedMilliseconds;
            if (CountingDown && now < _nextPasteAt)
            {
                UpdateCountdown(now);
                return;
            }

            IntPtr window = _desktop.ForegroundWindow();
            bool confirmed = window == _previousForeground;
            _previousForeground = window;

            if (window == ownWindow && window != IntPtr.Zero)
            {
                Pause(Pending && !EnterHeld ? "请检查原窗口草稿" : "请切到目标窗口");
                return;
            }

            // 松键不能等窗口恢复，也不能被修饰键或剪贴板阻塞。
            if (EnterHeld)
            {
                if (now >= _enterAt || window != PasteWindow)
                {
                    FinishEnter();
                }

                return;
            }

            // 只在需要输入时处理短暂失焦，段间和粘贴后的等待期间不因单帧变化暂停。
            if (now < (Pending ? _enterAt : _nextPasteAt))
            {
                return;
            }

            if (window == IntPtr.Zero)
            {
                WaitForInput("未找到前台窗口");
                return;
            }

            if (CountingDown)
            {
                // 手动继续允许改换窗口。自动重试必须回到原窗口。
                if (!Pending || PasteWindow != window)
                {
                    _draftIndex = -1;
                }

                Mode = PlaybackMode.Playing;
            }

            if (Pending && window != PasteWindow)
            {
                WaitForInput("请切回原窗口");
                return;
            }

            if (_retryWindow != IntPtr.Zero && window != _retryWindow)
            {
                WaitForInput("目标窗口已切换");
                return;
            }

            // 段间一直在采样。回到上次发送的窗口可立即继续，换窗则需连续两次采样一致。
            // 通常在下一段到期前就已确认，恰好在发送时切换才需要等下一次 Tick。
            if (!Pending && _lastWindow != IntPtr.Zero && window != _lastWindow && !confirmed)
            {
                WaitForInput("前台窗口正在切换");
                return;
            }

            if (!InputReady(window))
            {
                return;
            }

            if (Pending)
            {
                PressEnter(timing);
            }
            else
            {
                Paste(window);
            }
        }

        // 复用播放计时器，下次 Tick 立即复核。连续失败时切换原因也不延长重试时间。
        private void WaitForInput(string reason)
        {
            long now = _clock.ElapsedMilliseconds;
            if (_retryUntil == 0)
            {
                _retryUntil = now + RetryLimitMs;
            }
            else if (now >= _retryUntil)
            {
                Pause(reason);
            }
        }

        private void ClearWait()
        {
            _retryUntil = 0;
            _retryWindow = IntPtr.Zero;
        }

        private bool InputReady(IntPtr window)
        {
            if (_desktop.HasModifiers())
            {
                _retryWindow = window;
                WaitForInput("请松开修饰键");
                return false;
            }

            if (_desktop.ForegroundWindow() != window)
            {
                _retryWindow = window;
                WaitForInput("目标窗口已切换");
                return false;
            }

            return true;
        }

        private void PressEnter(Intervals timing)
        {
            _keyboard.Press(KeyboardInput.Enter(false));
            EnterHeld = true;
            ClearWait();
            long pressedAt = _clock.ElapsedMilliseconds;
            _enterAt = pressedAt + EnterHoldMs;
            // 相邻两次回车按下相隔一个消息周期，提前 500 毫秒粘贴下一段。
            _nextPasteAt = pressedAt + timing.Message - EnterDelayMs;
        }

        private void Paste(IntPtr window)
        {
            string message = Document.Messages[Index];
            if (!MessageRules.Fits(message))
            {
                Pause();
                Status = "第 " + (Index + 1) + " 段超限，请停止后修改";
                return;
            }

            // 剪贴板操作可能派发嵌套窗口消息。_inTick 防止重复推进，但无法阻止停止后立即重启。
            // 返回时还要核对会话代次、前台窗口和修饰键，避免旧回调继续发送。
            int original = _generation;
            try
            {
                _desktop.WriteClipboard(message);
            }
            catch (ExternalException)
            {
                if (original == _generation && Mode == PlaybackMode.Playing)
                {
                    _retryWindow = window;
                    WaitForInput("剪贴板被占用");
                }

                return;
            }

            if (original != _generation || Mode != PlaybackMode.Playing)
            {
                return;
            }

            // 写入期间可能已失焦。恢复时重新写入，且只能粘贴到原窗口。
            if (!InputReady(window))
            {
                return;
            }

            // 部分按键被拦截时，粘贴可能已发生，不自动补按回车。
            _checkInputOnStart = true;
            _keyboard.PasteChord();
            _checkInputOnStart = false;
            ClearWait();
            PasteWindow = window;
            _draftIndex = Index;
            _enterAt = _clock.ElapsedMilliseconds + EnterDelayMs;
            Status = "已粘贴第 " + (Index + 1) + " 段，等待回车";
        }
    }
}
