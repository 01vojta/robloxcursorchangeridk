using System;
using System.Globalization;
using System.Windows.Data;

namespace RobloxCursorChanger.Shared
{
    /// <summary>Shows button and heading text in capitals, like the hand-lettered reference style.</summary>
    public sealed class UpperConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is string s ? s.ToUpper(culture) : value;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value;
    }
}
