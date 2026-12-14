using Microsoft.Win32;
using System;
using System.Reflection;
using System.Windows.Forms;

namespace VkMouseBattery
{
    internal static class StartupManager
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "VKMouseBattery";

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    string value = key == null ? null : key.GetValue(ValueName) as string;
                    return !String.IsNullOrWhiteSpace(value);
                }
            }
            catch { return false; }
        }

        public static void SetEnabled(bool enabled)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (key == null) throw new InvalidOperationException("无法打开当前用户的开机启动项。");
                if (enabled)
                {
                    string executable = Application.ExecutablePath;
                    key.SetValue(ValueName, "\"" + executable + "\" --autostart", RegistryValueKind.String);
                }
                else key.DeleteValue(ValueName, false);
            }
        }
    }
}
