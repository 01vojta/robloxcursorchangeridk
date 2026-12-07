using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using RobloxCursorChanger.Shared;

namespace RobloxCursorChanger.Setup
{
    public partial class SetupWindow : Window
    {
        bool _done;

        public SetupWindow()
        {
            InitializeComponent();
            bool installed = File.Exists(AppInfo.InstalledExe);
            VersionText.Text = $"Version {AppInfo.VersionText} setup";
            PathText.Text = "Goes to " + AppInfo.InstallDir;
            InstallButton.Content = installed ? "Update" : "Install";
            if (installed)
            {
                DesktopToggle.IsChecked = File.Exists(AppInfo.DesktopShortcut);
                StartMenuToggle.IsChecked = File.Exists(AppInfo.StartMenuShortcut);
            }
        }

        async void Install_Click(object sender, RoutedEventArgs e)
        {
            if (_done) { Close(); return; }
            bool desktop = DesktopToggle.IsChecked == true, startMenu = StartMenuToggle.IsChecked == true, launch = LaunchToggle.IsChecked == true;
            InstallButton.IsEnabled = CancelButton.IsEnabled = false;
            DesktopToggle.IsEnabled = StartMenuToggle.IsEnabled = LaunchToggle.IsEnabled = false;
            ShowStatus("Installing...");
            try
            {
                await Task.Run(() => Installer.Install(desktop, startMenu, launch));
                if (launch) { Close(); return; }
                _done = true;
                ShowStatus("All set! Find Roblox Cursor Changer in your Start menu" + (desktop ? " or on your desktop." : "."));
                InstallButton.Content = "Close";
                InstallButton.IsEnabled = true;
            }
            catch (Exception ex)
            {
                ShowStatus("Install failed: " + ex.Message);
                InstallButton.IsEnabled = CancelButton.IsEnabled = true;
                DesktopToggle.IsEnabled = StartMenuToggle.IsEnabled = LaunchToggle.IsEnabled = true;
            }
        }

        void ShowStatus(string text)
        {
            StatusText.Text = text;
            StatusText.Visibility = Visibility.Visible;
        }

        void Cancel_Click(object sender, RoutedEventArgs e) => Close();
    }
}
