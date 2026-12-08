using System;
using System.Globalization;
using System.Windows.Data;

namespace RobloxCursorChanger.Shared
{
    /// <summary>Shows button and heading text in capitals, like the hand-lettered reference style.</summary>
    public sealed class UpperConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is string s && !IsName(s) ? s.ToUpper(culture) : value;

        // Names like "1x1x1x1" keep their own spelling.
        static bool IsName(string s) => s.IndexOf(' ') < 0 && s.IndexOf('x') > 0 && char.IsDigit(s[0]);

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value;
    }
}
