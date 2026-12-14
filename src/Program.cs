using System;
using System.Linq;
using System.Windows.Forms;

namespace PetitBuy
{
    internal static class Program
    {
        // WinForms 剪贴板要求 STA。只在正式入口装配系统桌面和计时器，
        // 测试入口使用替身，避免注册全局热键或向真实窗口发送按键。
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            if (!RuntimeSupport.IsAvailable())
            {
                Environment.ExitCode = 3;
                if (!args.Contains("--check"))
                {
                    RuntimeSupport.ShowInstallHelp();
                }
                return;
            }

            try
            {
                try
                {
                    Typeface.Load();
                }
                catch (Exception ex)
                {
                    Environment.ExitCode = 4;
                    if (!args.Contains("--check"))
                    {
                        MessageBox.Show("无法加载内置字体「PetitBuy UI」。请检查程序文件是否完整。\n\n" + ex.Message,
                            "PetitBuy · 字体加载失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    return;
                }

                using (var form = new MainForm(new WindowsDesktop(), new PlaybackClock()))
                {
                    if (args.Contains("--check"))
                    {
                        if (!form.IsReady || new MessageDocument("甲\r\n\n  \n乙").Messages.Length != 2 || KeyboardInput.NativeSize != 40)
                        {
                            Environment.ExitCode = 2;
                        }

                        return;
                    }

                    Application.Run(form);
                }
            }
            finally
            {
                Typeface.Release();
            }
        }
    }
}
