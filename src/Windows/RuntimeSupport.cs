using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PetitBuy
{
    internal static class RuntimeSupport
    {
        private const string FrameworkKey = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full";
        private const string DownloadUrl = "https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48";

        // 4.x 为就地升级。使用微软公布的最低 Release 值，兼容不同 Windows 版本和后续补丁。
        internal static bool SupportsRelease(int release)
        {
            return release >= 528040;
        }

        internal static bool IsAvailable()
        {
            try
            {
                object release = Registry.GetValue(FrameworkKey, "Release", null);
                return release is int && SupportsRelease((int)release);
            }
            catch (System.Security.SecurityException)
            {
                // 无读取权限时避免把已安装的运行环境误报为缺失。
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                return true;
            }
        }

        internal static void ShowInstallHelp()
        {
            var choice = MessageBox.Show(
                "PetitBuy 需要 .NET Framework 4.8 或更高版本。\n\n" +
                "要打开微软官方下载页吗？请选择 Runtime（运行时），安装后重新打开 PetitBuy。",
                "PetitBuy · 缺少运行环境", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            if (choice != DialogResult.Yes)
            {
                return;
            }

            try
            {
                using (Process.Start(new ProcessStartInfo(DownloadUrl) { UseShellExecute = true }))
                {
                }
            }
            catch (Win32Exception)
            {
                MessageBox.Show("请在浏览器中打开以下网址下载运行时。\n" + DownloadUrl, "PetitBuy");
            }
        }
    }
}
