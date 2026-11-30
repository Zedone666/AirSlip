using System;
using System.Windows.Forms;
using Microsoft.Win32;

public static class StartupManager
{
    public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string ValueName = "DesktopStickyNotes";

    public static bool IsEnabled()
    {
        try
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
            {
                if (key == null)
                {
                    return false;
                }
                object val = key.GetValue(ValueName);
                string raw = val as string;
                return !string.IsNullOrWhiteSpace(raw);
            }
        }
        catch
        {
            return false;
        }
    }

    public static bool SetEnabled(bool enabled, string executablePath, out string error)
    {
        error = null;
        try
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKeyPath))
            {
                if (key == null)
                {
                    error = Lang.T("无法打开当前用户的开机启动注册表项。", "Could not open the current user's startup registry key.");
                    return false;
                }
                if (enabled)
                {
                    string exe = string.IsNullOrWhiteSpace(executablePath)
                        ? Application.ExecutablePath
                        : executablePath.Trim();
                    key.SetValue(ValueName, "\"" + exe + "\"", RegistryValueKind.String);
                }
                else
                {
                    key.DeleteValue(ValueName, false);
                }
            }
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }
}
