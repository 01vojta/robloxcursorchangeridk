using System;
using System.Windows;
using Microsoft.Win32;

namespace RobloxCursorChanger.Shared
{
    /// <summary>Swaps the light and dark colour palettes while the app runs.</summary>
    public static class ThemeManager
    {
        public const string Auto = "Auto", Light = "Light", Dark = "Dark", OneX = "1x1x1x1", Sixer = "Sixer";

        /// <summary>Every theme you can pick. The character themes use the colours of those characters.</summary>
        public static readonly string[] All = { Auto, Light, Dark, OneX, Sixer };

        public static bool IsKnown(string mode) => Array.IndexOf(All, mode) >= 0;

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

        /// <summary>Palette file for a theme setting (Auto picks light or dark like Windows).</summary>
        public static string PaletteFor(string mode)
        {
            switch (mode)
            {
                case Light: return "ColorsLight";
                case Dark: return "ColorsDark";
                case OneX: return "Colors1x1x1x1";
                case Sixer: return "ColorsSixer";
                default: return SystemPrefersDark() ? "ColorsDark" : "ColorsLight";
            }
        }

        public static void Apply(string mode) => ApplyPalette(PaletteFor(mode));

        public static void ApplyDark(bool dark) => ApplyPalette(dark ? "ColorsDark" : "ColorsLight");

        static void ApplyPalette(string file)
        {
            var dicts = Application.Current.Resources.MergedDictionaries;
            var palette = new ResourceDictionary
            {
                Source = new Uri($"pack://application:,,,/{typeof(ThemeManager).Assembly.GetName().Name};component/{file}.xaml", UriKind.Absolute),
            };
            if (dicts.Count > 0) dicts[0] = palette;
            else dicts.Insert(0, palette);
            IsDark = file != "ColorsLight";
            Changed?.Invoke(null, EventArgs.Empty);
        }
    }
}
