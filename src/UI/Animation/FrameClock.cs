using Microsoft.Win32.SafeHandles;
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PetitBuy
{
    // One UI callback for all active effects. The timer thread never paints or
    // touches application state. No periodic wake-ups while the window is idle.
    internal sealed class FrameClock : IDisposable
    {
        [StructLayout(LayoutKind.Explicit, Size = 220)]
        private struct DisplayMode
        {
            [FieldOffset(68)]
            public ushort Size;
            [FieldOffset(184)]
            public uint Frequency;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplaySettings(string device, int mode, ref DisplayMode info);
        [DllImport("kernel32.dll", EntryPoint = "CreateWaitableTimerExW")]
        private static extern SafeWaitHandle CreateTimer(IntPtr attr, IntPtr name, uint flags, uint access);
        [DllImport("kernel32.dll")]
        private static extern bool SetWaitableTimer(SafeWaitHandle handle, ref long due, int period, IntPtr callback, IntPtr state, bool resume);
        private sealed class Alarm : System.Threading.WaitHandle
        {
            public Alarm(SafeWaitHandle timer)
            {
                SafeWaitHandle = timer;
            }
        }

        private readonly Form _form;
        private readonly Alarm _alarm;
        private readonly System.Threading.RegisteredWaitHandle _registration;
        private readonly Timer _fallback = new Timer();
        private readonly Action _dispatch;
        private Action _listeners;
        private bool _pending, _dispatching;
        private volatile bool _disposed;
        private string _monitor;
        private double _deadline, _step;
        private int _lateFrames, _goodFrames;
        private static double Millis
        {
            get
            {
                return Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
            }
        }

        public int Hz { get; private set; }

        public bool Active
        {
            get
            {
                return _listeners != null;
            }
        }

        public static int Cap(uint hz)
        {
            return hz < 2 ? 60 : (int)Math.Min(120u, hz);
        }

        public FrameClock(Form owner)
        {
            _form = owner;
            _dispatch = Frame;
            // High resolution, auto reset, one shot. No system-wide timer changes.
            SafeWaitHandle timer = CreateTimer(IntPtr.Zero, IntPtr.Zero, 2, 0x100002);
            if (!timer.IsInvalid)
            {
                _alarm = new Alarm(timer);
                _registration = System.Threading.ThreadPool.RegisterWaitForSingleObject(_alarm, Wake, null, -1, false);
            }
            else
            {
                timer.Dispose();
            }

            _fallback.Tick += delegate
            {
                _fallback.Stop();
                Frame();
            };
            Hz = 60;
            _step = 1000.0 / Hz;
        }

        public void RefreshRate(bool force = false)
        {
            if (_disposed || !_form.IsHandleCreated || _form.WindowState == FormWindowState.Minimized)
            {
                return;
            }

            string device = Screen.FromControl(_form).DeviceName;
            if (device == _monitor && !force)
            {
                return;
            }

            _monitor = device;
            var mode = new DisplayMode
            {
                Size = (ushort)Marshal.SizeOf(typeof(DisplayMode))
            };
            ApplyRate(EnumDisplaySettings(device, -1, ref mode) ? mode.Frequency : 60u);
        }

        public void ApplyRate(uint rate)
        {
            Hz = Cap(rate);
            _step = 1000.0 / Hz;
            _lateFrames = _goodFrames = 0;
        }

        public void Add(Action listener)
        {
            _listeners += listener;
            if (_pending || _dispatching)
            {
                return;
            }

            _step = 1000.0 / Hz;
            _lateFrames = _goodFrames = 0;
            _deadline = Millis + _step;
            Schedule();
        }

        public void Remove(Action listener)
        {
            _listeners -= listener;
        }

        private void Schedule()
        {
            if (_disposed || _listeners == null || _pending)
            {
                return;
            }

            _pending = true;
            double delay = Math.Max(1, _deadline - Millis);
            long due = -(long)(delay * 10000);
            if (_alarm != null && SetWaitableTimer(_alarm.SafeWaitHandle, ref due, 0, IntPtr.Zero, IntPtr.Zero, false))
            {
                return;
            }

            _fallback.Interval = Math.Max(16, (int)Math.Ceiling(delay));
            _fallback.Start();
        }

        private void Wake(object state, bool timedOut)
        {
            if (_disposed)
            {
                return;
            }

            try
            {
                _form.BeginInvoke(_dispatch);
            }
            catch (InvalidOperationException)
            { /* owner closed before dispatch */
            }
        }

        private void Frame()
        {
            _pending = false;
            if (_disposed || _listeners == null)
            {
                return;
            }

            double now = Millis;
            if (now < _deadline - .2)
            {
                Schedule();
                return;
            }

            double baseStep = 1000.0 / Hz;
            // Back off after sustained UI thread delays, recover after stable frames.
            if (now - _deadline > _step * .4)
            {
                _goodFrames = 0;
                if (++_lateFrames >= 2)
                {
                    _step = Math.Min(Math.Max(baseStep, 1000.0 / 30), _step * 1.5);
                    _lateFrames = 0;
                }
            }
            else
            {
                _lateFrames = 0;
                if (++_goodFrames >= 8)
                {
                    _step = Math.Max(baseStep, _step * .8);
                    _goodFrames = 0;
                }
            }

            _deadline = Math.Max(_deadline + _step, now + _step * .85);
            _dispatching = true;
            try
            {
                _listeners();
            }
            finally
            {
                _dispatching = false;
                Schedule();
            }
        }

        public void Dispose()
        {
            _disposed = true;
            _listeners = null;
            _fallback.Dispose();
            if (_registration != null)
            {
                _registration.Unregister(null);
            }

            if (_alarm != null)
            {
                _alarm.Dispose();
            }
        }
    }
}
