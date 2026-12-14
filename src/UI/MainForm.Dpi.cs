using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PetitBuy
{
    internal sealed partial class MainForm
    {
        private const int WM_DPICHANGED = 0x02E0;
        private int _windowDpi = 96;
        private int _layoutDpi = 96;
        private bool _applyingDpi;
        private Font _uiFont;
        private Font _editorFont;

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr window);

        // PerMonitorV2 由嵌入 EXE 的清单声明。没有 WinForms 配置节时，
        // DeviceDpi 可能固定为 96，窗口尺寸与原生 EDIT 字体统一使用 HWND 的 DPI。
        private int ReadWindowDpi()
        {
            try
            {
                uint dpi = GetDpiForWindow(Handle);
                if (dpi > 0)
                {
                    return (int)dpi;
                }
            }
            catch (EntryPointNotFoundException)
            {
                // Windows 10 1607 之前没有 GetDpiForWindow。
            }

            using (var graphics = CreateGraphics())
            {
                return (int)Math.Round(graphics.DpiX);
            }
        }

        // 高缩放的小屏幕可能容不下整个窗口。两侧各留 10 个逻辑像素，让字号和布局一起缩小。
        private static int FitDpi(int dpi, Size area)
        {
            int limit = Math.Min(area.Width * 96 / 500, area.Height * 96 / 320);
            return Math.Min(dpi, Math.Max(96, limit));
        }

        private void ApplyWindowDpi(int dpi, Rectangle placement, bool initial)
        {
            _applyingDpi = true;
            SuspendLayout();
            try
            {
                _windowDpi = dpi;
                Rectangle area = initial ? placement : Screen.FromPoint(placement.Location).WorkingArea;
                int layoutDpi = FitDpi(_windowDpi, area.Size);
                if (_uiFont == null || layoutDpi != _layoutDpi)
                {
                    _layoutDpi = layoutDpi;
                    var previousUi = _uiFont;
                    var previousEditor = _editorFont;
                    // 点数先换算成当前屏幕的像素。GDI 与 GDI+ 都不再套用主屏幕的 DPI。
                    float pixelsPerPoint = UiZoom * layoutDpi / 72f;
                    Font = _uiFont = Typeface.Create(9.5f * pixelsPerPoint, GraphicsUnit.Pixel);
                    _editor.Font = _editorFont = Typeface.Create(9f * pixelsPerPoint, GraphicsUnit.Pixel);
                    if (previousUi != null)
                    {
                        previousUi.Dispose();
                        previousEditor.Dispose();
                    }
                }

                Size size = WindowSize;
                int gap = 10 * layoutDpi / 96;
                Point origin = initial
                    ? new Point(placement.Right - size.Width - gap, placement.Top + gap)
                    : placement.Location;
                Bounds = new Rectangle(origin, size);
                Arrange();
                _frames.RefreshRate(true);
            }
            finally
            {
                ResumeLayout(false);
                _applyingDpi = false;
            }

            Invalidate(true);
        }
    }
}
