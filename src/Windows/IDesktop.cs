using System;
using System.Windows.Forms;

namespace PetitBuy
{
    // The UI never registers keys or touches the system clipboard directly.
    // The test harness supplies its own implementation of every operation.
    internal interface IDesktop
    {
        IntPtr ForegroundWindow();
        bool HasModifiers();
        uint Send(KeyboardInput[] events);
        string ReadClipboard();
        void WriteClipboard(string message);
        bool Register(IntPtr handle, int id, int modifiers, Keys key);
        bool Unregister(IntPtr handle, int id);
    }

    internal interface IPlaybackClock
    {
        long ElapsedMilliseconds { get; }

        void Restart();
    }
}
