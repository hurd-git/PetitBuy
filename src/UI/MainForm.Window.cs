using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PetitBuy
{
    internal sealed partial class MainForm
    {
        [DllImport("user32.dll", EntryPoint = "LoadCursorW", ExactSpelling = true)]
        private static extern IntPtr LoadCursor(IntPtr instance, IntPtr id);

        // .NET Framework 的 Cursors.Hand 自带 32px 图像。IDC_HAND 跟随系统指针方案和大小。
        // 句柄由 Windows 共享，不调用 DestroyCursor。
        private static readonly Cursor LinkCursor = LoadLinkCursor();

        private static Cursor LoadLinkCursor()
        {
            IntPtr hand = LoadCursor(IntPtr.Zero, (IntPtr)32649);
            return hand == IntPtr.Zero ? Cursors.Hand : new Cursor(hand);
        }

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        private static int ReadLineInfo(IntPtr window, int message)
        {
            return unchecked((int)SendMessage(window, message, IntPtr.Zero, IntPtr.Zero).ToInt64());
        }

        private void Arrange()
        {
            float z = UiScale;
            Func<int, int> d = n => (int)Math.Round(n * z);
            int w = Width, h = Height;
            using (var path = Soft(0, 0, w, h, d(30)))
            {
                Region = new Region(path);
            }

            int row = _editor.MeasureRowHeight();
            _editor.RowHeight = row;
            int rows = Math.Max(1, (h - d(122)) / row);
            _editor.SetBounds(d(20), d(46) + (h - d(108) - rows * row) / 2, w - d(55), rows * row);
            SendMessage(_editor.Handle, 0xD3, (IntPtr)1, (IntPtr)d(26));
            _scrollRail.SetBounds(w - d(30), d(59), d(10), h - d(134));
            _themeButton.SetBounds(d(10), d(5), d(34), d(34));
            _statusLabel.SetBounds(d(47), h - d(50), w - d(186), d(24));
            _playButton.SetBounds(w - d(72), h - d(51), d(60), d(40));
            _stopButton.SetBounds(w - d(127), h - d(51), d(48), d(40));
            _closeButton.SetBounds(w - d(46), d(7), d(34), d(28));
            _minimizeButton.SetBounds(w - d(81), d(7), d(32), d(28));
            _settingsButton.SetBounds(w - d(118), d(7), d(34), d(28));
            _settingsPanel.Bounds = ClientRectangle;
            if (_session.Active)
            {
                ShowPosition(false);
            }

            Invalidate();
        }

        // Keep the native minimize/restore transition while painting our own title bar.
        private const int GWL_STYLE = -16, WS_CAPTION = 0x00C00000, WS_SYSMENU = 0x00080000, WS_MINIMIZEBOX = 0x00020000, WS_MAXIMIZEBOX = 0x00010000;
        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        private const int WM_NCCALCSIZE = 0x83, WM_NCPAINT = 0x85, WM_NCACTIVATE = 0x86;

        private void EnableMinimizeAnimation()
        {
            // Apply styles after WinForms finishes initializing the handle. Putting the
            // caption in CreateParams adds a hidden frame to every restore calculation.
            int style = GetWindowLong(Handle, GWL_STYLE);
            int next = (style | WS_CAPTION | WS_SYSMENU | WS_MINIMIZEBOX) & ~WS_MAXIMIZEBOX;
            if (next == style)
            {
                return;
            }

            SetWindowLong(Handle, GWL_STYLE, next);
            const uint NoSize = 1, NoMove = 2, NoZOrder = 4, NoActivate = 16, FrameChanged = 32;
            SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, NoSize | NoMove | NoZOrder | NoActivate | FrameChanged);
        }

        // Composite child controls and their background in one pass on palette changes.
        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= 0x02000000;
                return p;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_DPICHANGED && _uiFont != null && !_applyingDpi && !Disposing)
            {
                int dpi = (int)(m.WParam.ToInt64() & 0xFFFF);
                if (dpi > 0 && m.LParam != IntPtr.Zero)
                {
                    // WM_DPICHANGED 的 RECT 只在本次消息期间有效。固定尺寸按设计稿重新计算，
                    // 位置取 Windows 建议的左上角，避免跨屏往返累积舍入误差。
                    var origin = new Point(Marshal.ReadInt32(m.LParam), Marshal.ReadInt32(m.LParam, 4));
                    ApplyWindowDpi(dpi, new Rectangle(origin, Size.Empty), false);
                    m.Result = IntPtr.Zero;
                    return;
                }
            }

            // The entire window is client area. Never draw the system caption over the skin.
            if (m.Msg == WM_NCCALCSIZE || m.Msg == WM_NCPAINT)
            {
                m.Result = IntPtr.Zero;
                return;
            }

            if (m.Msg == WM_NCACTIVATE)
            {
                m.LParam = (IntPtr)(-1);
            }

            if (m.Msg == 0x7E && _frames != null)
            {
                _frames.RefreshRate(true);
            }

            if (m.Msg == 0x312)
            {
                RunShortcut(unchecked((int)m.WParam.ToInt64()));
                return;
            }

            if (m.Msg == 0x20 && m.WParam == Handle && IsOverProgressBar(PointToClient(Cursor.Position)))
            {
                Cursor.Current = LinkCursor;
                m.Result = (IntPtr)1;
                return;
            }

            if (m.Msg == 0x21 && _session.Active)
            {
                m.Result = (IntPtr)3;
                return;
            }

            base.WndProc(ref m);
        }
    }
}
