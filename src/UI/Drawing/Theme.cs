using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace PetitBuy
{
    internal sealed partial class MainForm
    {
        private static int _theme;

        private static Color Palette(string dark, string milk, string snow)
        {
            return C(_theme == 0 ? dark : _theme == 1 ? milk : snow);
        }

        private static Color _footer, _accent, _muted, _track, _iconInk, _selection;
        private static Color _gold, _cream, _brown, _paper;

        private void ApplySkin()
        {
            _brown = Palette("41403C", "ECEAD5", "E2F4F3");
            _paper = Palette("3C2F27", "FFFBE9", "F5FCFC");
            _cream = Palette("FFFBD8", "594232", "15475B");
            _gold = Palette("F4C85D", "F7CB60", "A8DFE4");
            _footer = Palette("484743", "E2DFC5", "CDE9EB");
            _accent = Palette("FFDA70", "8D5729", "126780");
            _muted = Palette("68655E", "C3BCA1", "83B8C7");
            _track = Palette("342E2B", "E6DDC4", "D8EEEE");
            _iconInk = Palette("594731", "594731", "173D51");
            _selection = Palette("D2A435", "FFE08C", "A8DFE4");
            BackColor = _themeButton.BackColor = _settingsButton.BackColor = _minimizeButton.BackColor = _closeButton.BackColor = _brown;
            _statusLabel.BackColor = _stopButton.BackColor = _playButton.BackColor = _footer;
            _statusLabel.ForeColor = _accent;
            _editor.BackColor = _scrollRail.BackColor = _paper;
            _editor.ForeColor = _cream;
            Invalidate(true);
        }

        private void CycleTheme()
        {
            _theme = (_theme + 1) % SettingsStore.ThemeNames.Length;
            ApplySkin();
            Refresh();
            // A read-only directory should not prevent switching for this session.
            SettingsStore.Save(_stopKey.Key, _playKey.Key, _intervals, _theme);
        }

        // The palette is fixed. Parse each color only once on the UI thread.
        private static readonly Dictionary<string, Color> Colors = new Dictionary<string, Color>(StringComparer.Ordinal);

        private static Color C(string hex)
        {
            Color value;
            if (!Colors.TryGetValue(hex, out value))
            {
                value = ColorTranslator.FromHtml("#" + hex);
                Colors.Add(hex, value);
            }

            return value;
        }

        private static Color Mix(Color a, Color b, float t)
        {
            return Color.FromArgb((int)Math.Round(a.R + (b.R - a.R) * t), (int)Math.Round(a.G + (b.G - a.G) * t), (int)Math.Round(a.B + (b.B - a.B) * t));
        }
    }
}
