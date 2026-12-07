using System;
using System.IO;
using System.Reflection;

namespace RobloxCursorChanger.Shared
{
    /// <summary>Names, folders and registry keys shared by the app and its installer.</summary>
    public static class AppInfo
    {
        public const string Name = "Roblox Cursor Changer";
        public const string ExeName = "RobloxCursorChanger.exe";
        public const string ProcessName = "RobloxCursorChanger";
        public const string FolderName = "RobloxCursorChanger";
        public const string RepoOwner = "01vojta";
        public const string RepoName = "robloxcursorchangeridk";

        public const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\RobloxCursorChanger";
        public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public const string RunValue = "RobloxCursorChanger";

        public static string RepoUrl => $"https://github.com/{RepoOwner}/{RepoName}";

        public static Version Version
        {
            get
            {
                var v = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);
                return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
            }
        }

        public static string VersionText => Version.ToString(3);

        static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        /// <summary>Where the installer puts the program (per user, no admin needed).</summary>
        public static string InstallDir => Path.Combine(Local, "Programs", FolderName);
        public static string InstalledExe => Path.Combine(InstallDir, ExeName);

        /// <summary>Settings and presets (roams with the Windows profile).</summary>
        public static string RoamingDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), FolderName);

        /// <summary>Downloads, backups of Roblox's own cursors, and the applied set.</summary>
        public static string LocalDir => Path.Combine(Local, FolderName);

        public static string DesktopShortcut =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Name + ".lnk");

        public static string StartMenuShortcut =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Name + ".lnk");
    }
}
