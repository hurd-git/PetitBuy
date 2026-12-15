using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PetitBuy
{
    internal sealed class WindowsDesktop : IDesktop
    {
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")]
        private static extern uint SendInput(uint n, KeyboardInput[] events, int size);
        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr window, int id, int modifiers, Keys key);
        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr window, int id);

        public IntPtr ForegroundWindow()
        {
            return GetForegroundWindow();
        }

        public bool HasModifiers()
        {
            return GetAsyncKeyState(16) < 0 || GetAsyncKeyState(17) < 0 || GetAsyncKeyState(18) < 0 || GetAsyncKeyState(91) < 0 || GetAsyncKeyState(92) < 0;
        }

        public uint Send(KeyboardInput[] events)
        {
            return SendInput((uint)events.Length, events, KeyboardInput.NativeSize);
        }

        public string ReadClipboard()
        {
            return Clipboard.GetText();
        }

        public void WriteClipboard(string message)
        {
            // 由播放计时器分次重试，避免剪贴板被占用时在 UI 线程内同步等待。
            var data = new DataObject();
            data.SetText(message, TextDataFormat.UnicodeText);
            Clipboard.SetDataObject(data, true, 0, 0);
        }

        public bool Register(IntPtr handle, int id, int modifiers, Keys key)
        {
            return RegisterHotKey(handle, id, modifiers, key);
        }

        public bool Unregister(IntPtr handle, int id)
        {
            return UnregisterHotKey(handle, id);
        }
    }

    internal sealed class PlaybackClock : IPlaybackClock
    {
        private readonly Stopwatch _stopwatch = new Stopwatch();
        public long ElapsedMilliseconds
        {
            get
            {
                return _stopwatch.ElapsedMilliseconds;
            }
        }

        public void Restart()
        {
            _stopwatch.Restart();
        }
    }
}
