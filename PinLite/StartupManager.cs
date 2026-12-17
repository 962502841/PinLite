using System;
using System.Diagnostics;
using Microsoft.Win32;

namespace PinLite
{
    internal static class StartupManager
    {
        const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName = "PinLite";

        public static void Apply(bool enabled)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true)
                ?? Registry.CurrentUser.CreateSubKey(RunKeyPath, true))
            {
                if (enabled)
                {
                    string path = Process.GetCurrentProcess().MainModule?.FileName;
                    if (string.IsNullOrWhiteSpace(path))
                        throw new InvalidOperationException("无法取得程序路径");
                    key.SetValue(ValueName, "\"" + path + "\"", RegistryValueKind.String);
                }
                else
                {
                    key.DeleteValue(ValueName, false);
                }
            }
        }
    }
}
