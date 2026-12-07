using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using RobloxCursorChanger.Core;
using RobloxCursorChanger.Shared;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace RobloxCursorChanger
{
    /// <summary>
    /// Tiny tray helper started with Windows ("--background"). Every few seconds it checks that the
    /// applied cursors are still in every Roblox version folder and puts them back after an update.
    /// </summary>
    public sealed class BackgroundHelper : IDisposable
    {
        const string MutexName = @"Local\RobloxCursorChanger.Background";
        Mutex _mutex;
        WinForms.NotifyIcon _icon;
        DispatcherTimer _timer;
        bool _busy, _first = true;

        public static bool IsRunning()
        {
            try { using (Mutex.OpenExisting(MutexName)) return true; }
            catch { return false; }
        }

        /// <summary>Starts the helper as its own process if it isn't running yet.</summary>
        public static void EnsureStarted()
        {
            if (IsRunning()) return;
            try { Process.Start(new ProcessStartInfo(CurrentExe, "--background") { UseShellExecute = false }); }
            catch { /* not fatal: the run-at-login entry will start it next time */ }
        }

        public static string CurrentExe => Process.GetCurrentProcess().MainModule.FileName;

        public bool Start()
        {
            _mutex = new Mutex(true, MutexName, out bool created);
            if (!created) { _mutex.Dispose(); _mutex = null; return false; }

            var menu = new WinForms.ContextMenuStrip();
            menu.Items.Add("Open Cursor Changer", null, (s, e) => OpenApp());
            menu.Items.Add("Re-apply cursors now", null, (s, e) => Tick());
            menu.Items.Add(new WinForms.ToolStripSeparator());
            menu.Items.Add("Stop keeping cursors", null, (s, e) => StopKeeping());

            _icon = new WinForms.NotifyIcon
            {
                Icon = Drawing.Icon.ExtractAssociatedIcon(CurrentExe),
                Text = "Roblox Cursor Changer: keeping your cursors",
                ContextMenuStrip = menu,
                Visible = true,
            };
            _icon.DoubleClick += (s, e) => OpenApp();

            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            _timer.Tick += (s, e) => Tick();
            _timer.Start();
            Tick();
            return true;
        }

        void OpenApp()
        {
            try { Process.Start(CurrentExe); } catch { }
        }

        void StopKeeping()
        {
            var s = AppSettings.Load();
            s.KeepAfterUpdates = false;
            s.Save();
            InstallHelper.SetRunAtLogin(false, CurrentExe);
            Application.Current.Shutdown();
        }

        async void Tick()
        {
            if (_busy) return;
            _busy = true;
            try
            {
                var settings = AppSettings.Load();
                if (!settings.KeepAfterUpdates) { Application.Current.Shutdown(); return; }
                if (!CursorApplier.HasApplied) return;

                var report = await Task.Run(() =>
                {
                    var targets = LauncherDetector.Detect(settings.CustomLaunchers)
                        .Where(t => t.IsAvailable && !settings.DisabledTargets.Contains(t.Id))
                        .ToList();
                    return CursorApplier.Reapply(targets);
                });

                if (report.FilesWritten > 0 && !_first)
                    _icon.ShowBalloonTip(4000, "Cursors put back",
                        "Roblox updated, so your custom cursors were applied again.", WinForms.ToolTipIcon.Info);
            }
            catch { /* try again on the next tick */ }
            finally
            {
                _first = false;
                _busy = false;
            }
        }

        public void Dispose()
        {
            _timer?.Stop();
            if (_icon != null) { _icon.Visible = false; _icon.Dispose(); }
            if (_mutex != null) { try { _mutex.ReleaseMutex(); } catch { } _mutex.Dispose(); }
        }
    }
}
