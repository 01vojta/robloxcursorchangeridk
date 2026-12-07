using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using RobloxCursorChanger.Shared;

namespace RobloxCursorChanger.Setup
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            ThemeManager.ApplyDark(ThemeManager.SystemPrefersDark());
            var args = e.Args.Select(a => a.Trim().ToLowerInvariant()).ToList();
            bool update = args.Contains("/update");
            if (update || args.Contains("/silent"))
            {
                // Called by the app's updater: keep the user's shortcut choices, then reopen the app.
                ShutdownMode = ShutdownMode.OnExplicitShutdown;
                bool firstInstall = !File.Exists(AppInfo.InstalledExe);
                try
                {
                    Installer.Install(
                        desktop: File.Exists(AppInfo.DesktopShortcut),
                        startMenu: firstInstall || File.Exists(AppInfo.StartMenuShortcut),
                        launch: update);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("The update couldn't be installed:\n\n" + ex.Message, AppInfo.Name, MessageBoxButton.OK, MessageBoxImage.Error);
                }
                Shutdown();
                return;
            }
            new SetupWindow().Show();
        }
    }

    public static class Installer
    {
        public static void Install(bool desktop, bool startMenu, bool launch)
        {
            InstallHelper.StopRunningCopies();
            Directory.CreateDirectory(AppInfo.InstallDir);

            var exe = AppInfo.InstalledExe;
            var tmp = exe + ".new";
            using (var payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.exe"))
            using (var file = File.Create(tmp))
            {
                if (payload == null) throw new InvalidOperationException("This installer is damaged (no program inside).");
                payload.CopyTo(file);
            }

            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    if (File.Exists(exe)) File.Delete(exe);
                    File.Move(tmp, exe);
                    break;
                }
                catch (IOException) when (attempt < 10) { Thread.Sleep(500); }
                catch (UnauthorizedAccessException) when (attempt < 10) { Thread.Sleep(500); }
            }

            if (desktop) InstallHelper.CreateShortcut(AppInfo.DesktopShortcut, exe);
            if (startMenu) InstallHelper.CreateShortcut(AppInfo.StartMenuShortcut, exe);
            InstallHelper.RegisterUninstall(AppInfo.VersionText, exe);
            if (InstallHelper.IsRunAtLogin()) InstallHelper.SetRunAtLogin(true, exe); // point the helper at the new copy

            if (launch) Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = AppInfo.InstallDir });
        }
    }
}
