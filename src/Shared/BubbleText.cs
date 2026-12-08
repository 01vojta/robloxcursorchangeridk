using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace RobloxCursorChanger.Shared
{
    /// <summary>
    /// Chunky sticker lettering: every letter gets a fill colour, a thick dark outline and a white
    /// "sticker" rim, and the letters bob and tilt a little so it looks hand drawn.
    /// </summary>
    public sealed class BubbleText : FrameworkElement
    {
        static readonly string[] Rainbow = { "Pink", "Orange", "Yellow", "Lime", "Cyan", "Purple" };

        public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
            nameof(Text), typeof(string), typeof(BubbleText),
            new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(
            nameof(Size), typeof(double), typeof(BubbleText),
            new FrameworkPropertyMetadata(26.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>Comma separated palette keys used letter by letter, e.g. "Pink" or "Pink,Yellow". Empty = rainbow.</summary>
        public static readonly DependencyProperty ColorsProperty = DependencyProperty.Register(
            nameof(Colors), typeof(string), typeof(BubbleText),
            new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty WiggleProperty = DependencyProperty.Register(
            nameof(Wiggle), typeof(bool), typeof(BubbleText),
            new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

        public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
        public double Size { get => (double)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
        public string Colors { get => (string)GetValue(ColorsProperty); set => SetValue(ColorsProperty, value); }
        public bool Wiggle { get => (bool)GetValue(WiggleProperty); set => SetValue(WiggleProperty, value); }

        // The theme can change the lettering: font (HeadFont), wobble (LetterWiggle) and sticker rim size (LetterRim).
        Typeface Face => new Typeface(TryFindResource("HeadFont") as FontFamily ?? new FontFamily("Segoe UI Black"),
                                      FontStyles.Normal, FontWeights.Black, FontStretches.Normal);
        bool ThemeWiggle => !(TryFindResource("LetterWiggle") is bool b) || b;
        double RimFactor => TryFindResource("LetterRim") is double d ? d : 0.30;

        public BubbleText()
        {
            SnapsToDevicePixels = false;
            Loaded += (s, e) => { ThemeManager.Changed += OnTheme; InvalidateMeasure(); };
            Unloaded += (s, e) => ThemeManager.Changed -= OnTheme;
        }

        void OnTheme(object sender, EventArgs e) { InvalidateMeasure(); InvalidateVisual(); }

        double Rim => Size * RimFactor;
        double Spacing => Size * 0.04;

        FormattedText Glyph(string ch) =>
            new FormattedText(ch, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, Size, Brushes.Black,
                              VisualTreeHelper.GetDpi(this).PixelsPerDip);

        protected override Size MeasureOverride(Size available)
        {
            double w = 0;
            foreach (var c in Text ?? "") w += Glyph(c.ToString()).WidthIncludingTrailingWhitespace + Spacing;
            return new Size(w + Rim * 2, Size * 1.32 + Rim * 2);
        }

        Brush Pick(int i)
        {
            var keys = string.IsNullOrWhiteSpace(Colors) ? Rainbow : Colors.Split(',');
            return TryFindResource(keys[i % keys.Length].Trim()) as Brush ?? Brushes.HotPink;
        }

        protected override void OnRender(DrawingContext dc)
        {
            var text = Text ?? "";
            var outline = TryFindResource("Outline") as Brush ?? Brushes.Black;
            var sticker = TryFindResource("Sticker") as Brush ?? Brushes.White;
            var rimPen = new Pen(sticker, Rim * 2) { LineJoin = PenLineJoin.Round };
            var inkPen = new Pen(outline, Size * 0.13) { LineJoin = PenLineJoin.Round };

            // Build every letter first, so the white rims can sit under all of them like one sticker.
            var letters = new (Geometry geo, Brush fill)[text.Length];
            double x = Rim;
            int colour = 0;
            for (int i = 0; i < text.Length; i++)
            {
                var ft = Glyph(text[i].ToString());
                if (!char.IsWhiteSpace(text[i]))
                {
                    var g = ft.BuildGeometry(new Point(x, Rim + Size * 0.08));
                    if (Wiggle && ThemeWiggle)
                    {
                        var b = g.Bounds;
                        var t = new TransformGroup();
                        t.Children.Add(new RotateTransform(i % 2 == 0 ? -4 : 3.5, b.X + b.Width / 2, b.Y + b.Height / 2));
                        t.Children.Add(new TranslateTransform(0, (i % 3 - 1) * Size * 0.045));
                        g = Geometry.Combine(g, Geometry.Empty, GeometryCombineMode.Union, t);
                    }
                    letters[i] = (g, Pick(colour++));
                }
                x += ft.WidthIncludingTrailingWhitespace + Spacing;
            }
            foreach (var l in letters) if (l.geo != null) dc.DrawGeometry(sticker, rimPen, l.geo);
            foreach (var l in letters) if (l.geo != null) dc.DrawGeometry(null, inkPen, l.geo);
            foreach (var l in letters) if (l.geo != null) dc.DrawGeometry(l.fill, null, l.geo);
        }
    }
}
