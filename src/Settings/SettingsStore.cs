using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;

namespace PetitBuy
{
    internal sealed class Config
    {
        public Keys Stop = Keys.F8, Play = Keys.F9;
        public Intervals Timing = Intervals.Defaults;
        public int Theme;
    }

    internal static class SettingsStore
    {
        internal static readonly string ConfigPath = Path.Combine(Application.StartupPath, "config.ini");
        internal static readonly string[] ThemeNames =
        {
            "Dark",
            "Cream",
            "Snow"
        };
        // 仅在 config.ini 缺失时导入旧版分散配置。读取失败时保留磁盘原件，
        // 避免用默认值覆盖暂时被锁定或无权限读取的设置。
        public static Config Load()
        {
            var result = new Config();
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            bool createConfig = !File.Exists(ConfigPath);
            var paths = createConfig
                ? new[] { "hotkeys.ini", "timing.ini", "theme.ini" }
                : new[] { Path.GetFileName(ConfigPath) };
            foreach (string name in paths)
            {
                string path = Path.Combine(Application.StartupPath, name);
                try
                {
                    if (!File.Exists(path))
                    {
                        continue;
                    }

                    foreach (string line in File.ReadAllLines(path))
                    {
                        int eq = line.IndexOf('=');
                        if (eq <= 0)
                        {
                            continue;
                        }

                        string key = line.Substring(0, eq).Trim();
                        // A duplicate is ambiguous. Fall back only for the affected setting.
                        values[key] = values.ContainsKey(key) ? "" : line.Substring(eq + 1).Trim();
                    }
                }
                catch (IOException)
                {
                    createConfig = false;
                }
                catch (UnauthorizedAccessException)
                {
                    createConfig = false;
                }
            }

            string text;
            bool hasStop = TryReadKey(values, "Stop", ref result.Stop);
            bool hasPlay = TryReadKey(values, "Play", ref result.Play);
            if (result.Stop != Keys.None && result.Stop == result.Play)
            {
                // 显式绑定优先于回退值。配置中两项都指定了同一个键时，保留第一项（停止）。
                if (!hasStop && hasPlay)
                {
                    result.Stop = Keys.None;
                }
                else
                {
                    result.Play = Keys.None;
                }
            }

            int message = ReadInterval(values, "MessageMs", Intervals.MinMessage, Intervals.MaxMessage, Intervals.Defaults.Message);
            int enter = ReadInterval(values, "EnterMs", Intervals.MinEnter, Intervals.MaxMessage / 2, Intervals.Defaults.Enter);
            result.Timing = new Intervals(message, enter);

            if (values.TryGetValue("Theme", out text))
            {
                result.Theme = Math.Max(0, Array.FindIndex(ThemeNames, n => string.Equals(n, text, StringComparison.OrdinalIgnoreCase)));
            }

            if (createConfig)
            {
                Save(result.Stop, result.Play, result.Timing, result.Theme);
            }

            return result;
        }

        private static bool TryReadKey(Dictionary<string, string> values, string name, ref Keys key)
        {
            string text;
            Keys parsed;
            if (!values.TryGetValue(name, out text) || !Enum.TryParse(text, true, out parsed))
            {
                return false;
            }

            // 旧版本允许绑定单独的 Delete，升级后释放它，避免拦截文本编辑。
            if (parsed == Keys.Delete)
            {
                parsed = Keys.None;
            }

            if (parsed != Keys.None && !HotkeyRules.Allowed(parsed))
            {
                return false;
            }

            key = parsed;
            return true;
        }

        private static int ReadInterval(Dictionary<string, string> values, string name, int min, int max, int fallback)
        {
            string text;
            int value;
            return values.TryGetValue(name, out text) && int.TryParse(text, out value) && value >= min && value <= max
                ? value : fallback;
        }

        public static bool Save(Keys stop, Keys play, Intervals timing, int skinIndex)
        {
            try
            {
                WriteSettings(ConfigPath, "[Hotkeys]", "Stop=" + stop, "Play=" + play, "", "[Timing]", "MessageMs=" + timing.Message, "EnterMs=" + timing.Enter, "", "[Appearance]", "Theme=" + ThemeNames[skinIndex]);
                return true;
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }

            return false;
        }

        // 在目标目录先写完整临时文件，再替换旧配置。保存失败时调用方可保留原有热键和间隔。
        private static void WriteSettings(string path, params string[] items)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllLines(temp, items);
                if (File.Exists(path))
                {
                    File.Replace(temp, path, null);
                }
                else
                {
                    File.Move(temp, path);
                }
            }
            finally
            {
                if (File.Exists(temp))
                {
                    File.Delete(temp);
                }
            }
        }
    }
}
