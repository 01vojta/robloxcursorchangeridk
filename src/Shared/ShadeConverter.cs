using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace RobloxCursorChanger.Shared
{
    /// <summary>
    /// Makes matching shades from an element's own fill, so outlines and bevels are a deeper,
    /// slightly warmer version of that colour instead of black.
    /// Parameter: border, lip, bevel, top, gradient (a top-to-bottom LinearGradientBrush) or glow.
    /// </summary>
    public sealed class ShadeConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (!(value is SolidColorBrush b)) return value;
            var c = b.Color;
            ToHsl(c, out double h, out double s, out double l);
            switch ((parameter as string ?? "border").ToLowerInvariant())
            {
                case "top": return Brush(FromHsl(h, s, l + (1 - l) * 0.20, c.A));
                case "gradient":
                    var g = new LinearGradientBrush(FromHsl(h, Math.Min(1, s * 1.02), l + (1 - l) * 0.20, c.A), c, 90);
                    g.Freeze();
                    return g;
                case "bevel": return Brush(FromHsl(Warm(h), Math.Min(1, s * 1.1), l * 0.72, (byte)(c.A * 0.6)));
                case "lip": return Brush(FromHsl(Warm(h), Math.Min(1, s * 1.15), l * 0.62, c.A));
                case "glow": return FromHsl(Warm(h), Math.Min(1, s * 1.15), l * 0.45, 255);
                default: return Brush(FromHsl(Warm(h), Math.Min(1, s * 1.15), l * 0.50, c.A)); // border
            }
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;

        // Shift toward deeper reds/magentas, the way the reference shades yellow to orange and pink to berry.
        static double Warm(double h) => (h + 360 - 8) % 360;

        static SolidColorBrush Brush(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        static void ToHsl(Color c, out double h, out double s, out double l)
        {
            double r = c.R / 255.0, g = c.G / 255.0, bl = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, bl)), min = Math.Min(r, Math.Min(g, bl));
            l = (max + min) / 2;
            if (max == min) { h = 0; s = 0; return; }
            double d = max - min;
            s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
            if (max == r) h = (g - bl) / d + (g < bl ? 6 : 0);
            else if (max == g) h = (bl - r) / d + 2;
            else h = (r - g) / d + 4;
            h *= 60;
        }

        static Color FromHsl(double h, double s, double l, byte a)
        {
            l = Math.Max(0, Math.Min(1, l));
            if (s <= 0) { byte v = (byte)Math.Round(l * 255); return Color.FromArgb(a, v, v, v); }
            double q = l < 0.5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q;
            double hk = h / 360;
            return Color.FromArgb(a, Ch(p, q, hk + 1.0 / 3), Ch(p, q, hk), Ch(p, q, hk - 1.0 / 3));
        }

        static byte Ch(double p, double q, double t)
        {
            if (t < 0) t += 1; if (t > 1) t -= 1;
            double v = t < 1.0 / 6 ? p + (q - p) * 6 * t : t < 0.5 ? q : t < 2.0 / 3 ? p + (q - p) * (2.0 / 3 - t) * 6 : p;
            return (byte)Math.Round(Math.Max(0, Math.Min(1, v)) * 255);
        }
    }
}
