using System;
using System.Windows.Forms;

namespace PetitBuy
{
    internal static class HotkeyRules
    {
        public static bool Modifier(Keys code)
        {
            return code == Keys.ControlKey || code == Keys.ShiftKey || code == Keys.Menu || (code >= Keys.LShiftKey && code <= Keys.RMenu) || code == Keys.LWin || code == Keys.RWin;
        }

        public static bool Allowed(Keys key)
        {
            if (key == Keys.Delete)
            {
                return false;
            }

            var code = key & Keys.KeyCode;
            return code >= Keys.Back && (int)code <= 254 && Enum.IsDefined(typeof(Keys), code) && !Modifier(code) && code != Keys.F12 && code != Keys.Escape && code != Keys.Return && key != (Keys.Control | Keys.V) && (key & ~(Keys.KeyCode | Keys.Shift | Keys.Control | Keys.Alt)) == 0;
        }

        public static string KeyName(Keys key)
        {
            Keys code = key & Keys.KeyCode;
            string name = code >= Keys.D0 && code <= Keys.D9 ? ((int)code - (int)Keys.D0).ToString() : code.ToString();
            if (code >= Keys.NumPad0 && code <= Keys.NumPad9)
            {
                name = "Num" + ((int)code - (int)Keys.NumPad0);
            }

            if (code == Keys.Next)
            {
                name = "PgDn";
            }

            if (code == Keys.Prior)
            {
                name = "PgUp";
            }

            if (code == Keys.Back)
            {
                name = "Back";
            }

            if (code == Keys.Delete)
            {
                name = "Del";
            }

            if (code == Keys.Insert)
            {
                name = "Ins";
            }

            if (code == Keys.OemMinus)
            {
                name = "-";
            }

            if (code == Keys.Oemplus)
            {
                name = "=";
            }

            if (code == Keys.Oemcomma)
            {
                name = ",";
            }

            if (code == Keys.OemPeriod)
            {
                name = ".";
            }

            if (code == Keys.Oem1)
            {
                name = ";";
            }

            if (code == Keys.Oem2)
            {
                name = "/";
            }

            if (code == Keys.Oem3)
            {
                name = "`";
            }

            if (code == Keys.Oem4)
            {
                name = "[";
            }

            if (code == Keys.Oem5)
            {
                name = "\\";
            }

            if (code == Keys.Oem6)
            {
                name = "]";
            }

            if (code == Keys.Oem7)
            {
                name = "'";
            }

            return ((key & Keys.Control) != 0 ? "Ctrl+" : "") + ((key & Keys.Alt) != 0 ? "Alt+" : "") + ((key & Keys.Shift) != 0 ? "Shift+" : "") + name;
        }
    }
}
