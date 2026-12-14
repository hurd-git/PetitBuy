using System;
using System.Windows.Forms;

namespace PetitBuy
{
    internal sealed partial class MainForm
    {
        private sealed class Motion : IDisposable
        {
            private readonly Control _owner;
            private readonly Action _advance;
            private FrameClock _current;

            public Motion(Control control, Action update)
            {
                _owner = control;
                _advance = update;
            }

            public bool Enabled
            {
                get
                {
                    return _current != null;
                }
            }

            public void Start()
            {
                if (Enabled || _owner.IsDisposed)
                {
                    return;
                }

                var form = _owner as MainForm ?? _owner.FindForm() as MainForm;
                if (form == null || form._frames == null)
                {
                    return;
                }

                _current = form._frames;
                _current.Add(_advance);
            }

            public void Stop()
            {
                if (!Enabled)
                {
                    return;
                }

                _current.Remove(_advance);
                _current = null;
            }

            public void Dispose()
            {
                Stop();
            }
        }
    }
}
