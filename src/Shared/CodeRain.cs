using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace RobloxCursorChanger.Shared
{
    /// <summary>Falling columns of glyphs for the 1x1x1x1 theme. Cheap: one redraw about 14 times a second.</summary>
    public sealed class CodeRain : FrameworkElement
    {
        const string Glyphs = "01x1x1x1x0110ｱｲｳｴｵｶｷｸｹｺｻｼｽｾｿﾀﾁﾂﾃﾄ4D∞#$%&";
        const double Cell = 18;

        readonly Random _rnd = new Random(1111);
        readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(70) };
        double[] _heads = new double[0];
        double[] _speeds = new double[0];
        int[] _lengths = new int[0];
        int _tick;

        static readonly Typeface Face = new Typeface(new FontFamily("Consolas, MS Gothic"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

        public CodeRain()
        {
            IsHitTestVisible = false;
            _timer.Tick += (s, e) => { Step(); InvalidateVisual(); };
            Loaded += (s, e) => _timer.Start();
            Unloaded += (s, e) => _timer.Stop();
            IsVisibleChanged += (s, e) => { if (IsVisible) _timer.Start(); else _timer.Stop(); };
        }

        void EnsureColumns()
        {
            int cols = Math.Max(1, (int)(ActualWidth / Cell));
            if (_heads.Length == cols) return;
            _heads = new double[cols]; _speeds = new double[cols]; _lengths = new int[cols];
            for (int i = 0; i < cols; i++) Reset(i, true);
        }

        void Reset(int i, bool anywhere)
        {
            _heads[i] = anywhere ? _rnd.NextDouble() * (ActualHeight / Cell) : -_rnd.Next(0, 20);
            _speeds[i] = 0.25 + _rnd.NextDouble() * 0.6;
            _lengths[i] = 6 + _rnd.Next(0, 18);
        }

        void Step()
        {
            EnsureColumns();
            _tick++;
            double rows = ActualHeight / Cell;
            for (int i = 0; i < _heads.Length; i++)
            {
                _heads[i] += _speeds[i];
                if (_heads[i] - _lengths[i] > rows) Reset(i, false);
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            EnsureColumns();
            var green = (TryFindResource("Yellow") as SolidColorBrush)?.Color ?? Colors.Lime;
            var red = (TryFindResource("Pink") as SolidColorBrush)?.Color ?? Colors.Red;
            double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            for (int i = 0; i < _heads.Length; i++)
            {
                int head = (int)_heads[i];
                for (int k = 0; k < _lengths[i]; k++)
                {
                    int row = head - k;
                    if (row < 0 || row * Cell > ActualHeight) continue;
                    // Glyph changes now and then, seeded by position so it flickers rather than scrolls.
                    int g = (i * 31 + row * 17 + (_tick / (3 + (i % 4)))) % Glyphs.Length;
                    double fade = 1.0 - (double)k / _lengths[i];
                    var c = k == 0 ? Color.FromRgb(0xD8, 0xFF, 0xD8) : ((i * 7 + row) % 23 == 0 ? red : green);
                    c.A = (byte)(255 * (k == 0 ? 0.55 : 0.30 * fade));
                    var ft = new FormattedText(Glyphs[g].ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                                               Face, 14, new SolidColorBrush(c), dip);
                    dc.DrawText(ft, new Point(i * Cell + 2, row * Cell));
                }
            }
        }
    }
}
