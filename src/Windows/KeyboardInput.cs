using System;
using System.Runtime.InteropServices;

namespace PetitBuy
{
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    // Win32 INPUT on x64. Keep the layout and the size supplied to SendInput together.
    internal struct KeyboardInput
    {
        public static readonly int NativeSize = Marshal.SizeOf(typeof(KeyboardInput));
        [FieldOffset(0)]
        public int Type;
        [FieldOffset(8)]
        public ushort Key;
        [FieldOffset(10)]
        public ushort Scan;
        [FieldOffset(12)]
        public int Flags;

        public static KeyboardInput Enter(bool up)
        {
            return new KeyboardInput
            {
                Type = 1,
                Scan = 0x1C,
                Flags = 8 | (up ? 2 : 0)
            };
        }

        public KeyboardInput(ushort k, bool up) : this()
        {
            Type = 1;
            Key = k;
            Flags = up ? 2 : 0;
        }
    }

    internal sealed class KeyboardSender
    {
        private readonly IDesktop _desktop;

        public KeyboardSender(IDesktop desktop)
        {
            _desktop = desktop;
        }

        public void Press(params KeyboardInput[] keys)
        {
            if (_desktop.Send(keys) != keys.Length)
            {
                throw new InvalidOperationException("按键被系统拦截，请检查游戏和程序的权限等级。");
            }
        }

        public bool TryRelease(KeyboardInput keyUp)
        {
            var events = new[]
            {
                keyUp
            };
            return _desktop.Send(events) == 1 || _desktop.Send(events) == 1;
        }

        // SendInput can accept only the beginning of a chord. Release exactly the
        // keys still down, without replaying V when a paste may already have occurred.
        public void PasteChord()
        {
            var chord = new[]
            {
                new KeyboardInput(17, false),
                new KeyboardInput(86, false),
                new KeyboardInput(86, true),
                new KeyboardInput(17, true)
            };
            uint count = _desktop.Send(chord);
            if (count == 4)
            {
                return;
            }

            if (count > 0)
            {
                bool vReleased = count != 2 || TryRelease(chord[2]);
                bool ctrlReleased = TryRelease(chord[3]);
                if (!vReleased || !ctrlReleased)
                {
                    throw new InvalidOperationException("请手动松开 Ctrl 和 V");
                }
            }

            throw new InvalidOperationException("粘贴未完成，请检查输入框");
        }
    }
}
