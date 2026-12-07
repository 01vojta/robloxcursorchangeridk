using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace RobloxCursorChanger.Shared
{
    /// <summary>Shortcuts, the Apps &amp; features entry and the start-with-Windows entry.</summary>
    public static class InstallHelper
    {
        public static void CreateShortcut(string lnkPath, string target, string arguments = "")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(lnkPath));
            var type = Type.GetTypeFromProgID("WScript.Shell")
                       ?? throw new InvalidOperationException("Windows Script Host is not available.");
            object shell = Activator.CreateInstance(type);
            try
            {
                dynamic sh = shell;
                object lnkObj = sh.CreateShortcut(lnkPath);
                try
                {
                    dynamic lnk = lnkObj;
                    lnk.TargetPath = target;
                    lnk.Arguments = arguments;
                    lnk.WorkingDirectory = Path.GetDirectoryName(target);
                    lnk.Description = "Change your Roblox mouse cursor";
                    lnk.IconLocation = target + ",0";
                    lnk.Save();
                }
                finally { Marshal.FinalReleaseComObject(lnkObj); }
            }
            finally { Marshal.FinalReleaseComObject(shell); }
        }

        public static void RemoveShortcuts()
        {
            TryDelete(AppInfo.DesktopShortcut);
            TryDelete(AppInfo.StartMenuShortcut);
        }

        public static void RegisterUninstall(string version, string exePath)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(AppInfo.UninstallKey))
            {
                k.SetValue("DisplayName", AppInfo.Name);
                k.SetValue("DisplayVersion", version);
                k.SetValue("Publisher", AppInfo.RepoOwner);
                k.SetValue("DisplayIcon", exePath + ",0");
                k.SetValue("InstallLocation", Path.GetDirectoryName(exePath));
                k.SetValue("UninstallString", $"\"{exePath}\" --uninstall");
                k.SetValue("QuietUninstallString", $"\"{exePath}\" --uninstall --quiet");
                k.SetValue("URLInfoAbout", AppInfo.RepoUrl);
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                try
                {
                    var kb = new FileInfo(exePath).Length / 1024;
                    k.SetValue("EstimatedSize", (int)Math.Max(1, kb), RegistryValueKind.DWord);
                }
                catch { /* size is cosmetic */ }
            }
        }

        public static void UnregisterUninstall() =>
            Registry.CurrentUser.DeleteSubKeyTree(AppInfo.UninstallKey, false);

        public static bool IsRunAtLogin()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(AppInfo.RunKey))
                return k?.GetValue(AppInfo.RunValue) != null;
        }

        /// <summary>Starts the small "keep my cursors" helper when Windows starts.</summary>
        public static void SetRunAtLogin(bool enabled, string exePath)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(AppInfo.RunKey))
            {
                if (enabled) k.SetValue(AppInfo.RunValue, $"\"{exePath}\" --background");
                else if (k.GetValue(AppInfo.RunValue) != null) k.DeleteValue(AppInfo.RunValue, false);
            }
        }

        /// <summary>Closes other running copies of the app (window or tray helper).</summary>
        public static void StopRunningCopies(int timeoutMs = 4000)
        {
            int me = Process.GetCurrentProcess().Id;
            foreach (var p in Process.GetProcessesByName(AppInfo.ProcessName).Where(p => p.Id != me))
            {
                try
                {
                    if (!p.CloseMainWindow() || !p.WaitForExit(timeoutMs))
                    {
                        p.Kill();
                        p.WaitForExit(timeoutMs);
                    }
                }
                catch { /* already gone */ }
                finally { p.Dispose(); }
            }
        }

        static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }
    }
}
