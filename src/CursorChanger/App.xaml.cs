using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using RobloxCursorChanger.Core;
using RobloxCursorChanger.Shared;

namespace RobloxCursorChanger
{
    public partial class App : Application
    {
        BackgroundHelper _background;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DispatcherUnhandledException += OnUnhandled;
            var args = e.Args.Select(a => a.Trim().ToLowerInvariant()).ToList();

            if (args.Contains("--background"))
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown;
                _background = new BackgroundHelper();
                if (!_background.Start()) Shutdown();
                return;
            }

            if (args.Contains("--uninstall"))
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown;
                Uninstall(quiet: args.Contains("--quiet"));
                Shutdown();
                return;
            }

            var look = AppSettings.Load();
            ThemeManager.CharacterStyle = look.CharacterStyle;
            ThemeManager.Apply(look.ThemeMode);
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += (s, ev) =>
            {
                // Follow Windows switching between light and dark while the app is open.
                if (ev.Category == Microsoft.Win32.UserPreferenceCategory.General && AppSettings.Load().ThemeMode == ThemeManager.Auto)
                    Dispatcher.BeginInvoke(new Action(() => { ThemeManager.Apply(ThemeManager.Auto); (MainWindow as MainWindow)?.SyncThemeControls(); }));
            };

            var window = new MainWindow();
            MainWindow = window;
            window.Show();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _background?.Dispose();
            base.OnExit(e);
        }

        void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            try
            {
                Directory.CreateDirectory(AppInfo.LocalDir);
                File.AppendAllText(Path.Combine(AppInfo.LocalDir, "error.log"), $"[{DateTime.Now:u}] {e.Exception}\r\n\r\n");
            }
            catch { }
            if (_background != null) { e.Handled = true; return; } // the tray helper must never pop up dialogs
            MessageBox.Show("Something went wrong:\n\n" + e.Exception.Message, AppInfo.Name, MessageBoxButton.OK, MessageBoxImage.Error);
            e.Handled = true;
        }

        /// <summary>Called by Windows "Apps &amp; features" through the uninstall entry.</summary>
        static void Uninstall(bool quiet)
        {
            bool restore = true;
            if (!quiet)
            {
                var answer = MessageBox.Show(
                    "Remove Roblox Cursor Changer from this PC?\n\nYour presets stay in %AppData%\\RobloxCursorChanger in case you come back.",
                    AppInfo.Name, MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (answer != MessageBoxResult.Yes) return;
                restore = MessageBox.Show("Also put Roblox's default cursors back?", AppInfo.Name,
                    MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
            }

            InstallHelper.StopRunningCopies();
            if (restore)
            {
                try { CursorApplier.RestoreDefaults(LauncherDetector.Detect(AppSettings.Load().CustomLaunchers).Where(t => t.IsAvailable)); } catch { }
            }
            InstallHelper.SetRunAtLogin(false, "");
            InstallHelper.RemoveShortcuts();
            try { InstallHelper.UnregisterUninstall(); } catch { }
            try { if (Directory.Exists(AppInfo.LocalDir)) Directory.Delete(AppInfo.LocalDir, true); } catch { }

            // A running exe can't delete itself, so a hidden cmd removes the folder a moment after we exit.
            var exeDir = Path.GetDirectoryName(BackgroundHelper.CurrentExe);
            if (string.Equals(exeDir?.TrimEnd('\\'), AppInfo.InstallDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                Process.Start(new ProcessStartInfo("cmd.exe",
                    $"/c ping 127.0.0.1 -n 3 > nul & rmdir /s /q \"{AppInfo.InstallDir}\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WorkingDirectory = Path.GetTempPath(),
                });
            }
            if (!quiet) MessageBox.Show("Roblox Cursor Changer was removed.", AppInfo.Name, MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
