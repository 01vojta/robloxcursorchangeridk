using System;
using System.Windows;
using Microsoft.Win32;

namespace RobloxCursorChanger.Shared
{
    /// <summary>Swaps the light and dark colour palettes while the app runs.</summary>
    public static class ThemeManager
    {
        public const string Auto = "Auto", Light = "Light", Dark = "Dark";

        public static bool IsDark { get; private set; }

        /// <summary>Raised after the palette changes, for things drawn in code (like <see cref="BubbleText"/>).</summary>
        public static event EventHandler Changed;

        /// <summary>True when Windows is set to dark mode for apps.</summary>
        public static bool SystemPrefersDark()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    return k?.GetValue("AppsUseLightTheme") is int v && v == 0;
            }
            catch { return false; }
        }

        public static bool Resolve(string mode) =>
            mode == Dark || (mode != Light && SystemPrefersDark());

        public static void Apply(string mode) => ApplyDark(Resolve(mode));

        public static void ApplyDark(bool dark)
        {
            var dicts = Application.Current.Resources.MergedDictionaries;
            var palette = new ResourceDictionary
            {
                Source = new Uri($"pack://application:,,,/{typeof(ThemeManager).Assembly.GetName().Name};component/{(dark ? "ColorsDark" : "ColorsLight")}.xaml", UriKind.Absolute),
            };
            if (dicts.Count > 0) dicts[0] = palette;
            else dicts.Insert(0, palette);
            IsDark = dark;
            Changed?.Invoke(null, EventArgs.Empty);
        }
    }
}
