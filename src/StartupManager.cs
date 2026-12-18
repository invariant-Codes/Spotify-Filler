using System;
using System.IO;
using System.Reflection;
using Microsoft.Win32;

namespace SpotHush
{
    public static class StartupManager
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "SpotHush";

        public static string GetExecutablePath()
        {
            try
            {
                Assembly entry = Assembly.GetEntryAssembly();
                if (entry != null && !string.IsNullOrEmpty(entry.Location))
                {
                    return entry.Location;
                }
            }
            catch
            {
            }
            return System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
        }

        public static string BuildRunCommand(string exePath)
        {
            return "\"" + exePath + "\" --autostart";
        }

        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(ValueName);
                    string cmd = val as string;
                    if (string.IsNullOrEmpty(cmd)) return false;

                    string currentExe = GetExecutablePath();
                    return cmd.IndexOf(Path.GetFileName(currentExe), StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool SetAutoStart(bool enable, out string errorMessage)
        {
            errorMessage = "";
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key == null)
                    {
                        using (RegistryKey created = Registry.CurrentUser.CreateSubKey(RunKeyPath))
                        {
                            if (created == null)
                            {
                                errorMessage = "Could not open Windows startup registry key.";
                                return false;
                            }
                            if (enable)
                            {
                                created.SetValue(ValueName, BuildRunCommand(GetExecutablePath()), RegistryValueKind.String);
                            }
                            return true;
                        }
                    }

                    if (enable)
                    {
                        key.SetValue(ValueName, BuildRunCommand(GetExecutablePath()), RegistryValueKind.String);
                    }
                    else
                    {
                        if (key.GetValue(ValueName) != null)
                        {
                            key.DeleteValue(ValueName, false);
                        }
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
        }

        public static bool HasActiveStartupEntry()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(ValueName);
                    string cmd = val as string;
                    return !string.IsNullOrWhiteSpace(cmd);
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
