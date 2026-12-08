using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RobloxCursorChanger.Core;
using RobloxCursorChanger.Shared;

namespace RobloxCursorChanger
{
    /// <summary>
    /// A small editor for one cursor picture: move and resize it on a square transparent canvas,
    /// with a grid, centre guides and one-click centring based on the visible pixels.
    /// Saves a new PNG and leaves the original file alone.
    /// </summary>
    public partial class ImageEditorWindow : Window
    {
        /// <summary>Side of the saved square picture, in pixels.</summary>
        public const int CanvasSize = 512;
        const double View = 480;                      // side of the on-screen canvas
        const double K = View / CanvasSize;           // screen units per canvas pixel
        const double SnapDistance = 7;                // screen units

        BitmapSource _src;
        Int32Rect _content;                           // visible (non-transparent) part, in picture pixels
        string _name;
        double _s = 1, _x, _y;                        // picture scale and top-left corner, in canvas pixels
        bool _dragging, _syncing;
        Point _dragFrom;
        double _dragX, _dragY;

        /// <summary>The saved picture, or null if the editor was closed without saving.</summary>
        public string SavedPath { get; private set; }

        public ImageEditorWindow()
        {
            InitializeComponent();
            BuildGrid();
            var brush = new VisualBrush(PicLayer) { Viewbox = new Rect(0, 0, View, View), ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
            Preview64.Fill = brush;
            Preview32.Fill = brush;
        }

        public ImageEditorWindow(string path, string slotName) : this() => Open(path, slotName);

        public void Open(string path, string slotName)
        {
            _src = ImageTools.Load(path);
            _content = ImageTools.VisibleBounds(_src);
            _name = Regex.Replace(Path.GetFileNameWithoutExtension(path), @"-edited-\d{8}-\d{6}$", "");
            Pic.Source = _src;
            SubTitle.Text = string.IsNullOrEmpty(slotName) ? Path.GetFileName(path) : $"{slotName}  ·  {Path.GetFileName(path)}";
            Reset();
        }

        // ---------- geometry ----------

        double ContentCentreX => _x + (_content.X + _content.Width / 2.0) * _s;
        double ContentCentreY => _y + (_content.Y + _content.Height / 2.0) * _s;
        double ContentSide => Math.Max(_content.Width, _content.Height);

        /// <summary>The whole picture fitted and centred, exactly like the app did before editing.</summary>
        void Reset()
        {
            if (_src == null) return;
            _s = CanvasSize / (double)Math.Max(_src.PixelWidth, _src.PixelHeight);
            _x = (CanvasSize - _src.PixelWidth * _s) / 2;
            _y = (CanvasSize - _src.PixelHeight * _s) / 2;
            Layout();
        }

        void Centre()
        {
            _x += CanvasSize / 2.0 - ContentCentreX;
            _y += CanvasSize / 2.0 - ContentCentreY;
            Layout();
        }

        /// <summary>Scales so the visible part fills the canvas, then centres it.</summary>
        void Fit()
        {
            SetFill(100, keepCentre: false);
            Centre();
        }

        /// <summary>Sets how much of the canvas the visible part fills (percent), keeping its centre in place.</summary>
        void SetFill(double percent, bool keepCentre = true)
        {
            if (_src == null) return;
            double cx = ContentCentreX, cy = ContentCentreY;
            _s = Math.Max(0.01, CanvasSize * percent / 100.0 / ContentSide);
            if (keepCentre)
            {
                _x += cx - ContentCentreX;
                _y += cy - ContentCentreY;
            }
            Layout();
        }

        double Fill => ContentSide * _s / CanvasSize * 100.0;

        void Nudge(double dx, double dy)
        {
            _x += dx;
            _y += dy;
            Layout();
        }

        void Layout()
        {
            if (_src == null) return;
            Canvas.SetLeft(Pic, _x * K);
            Canvas.SetTop(Pic, _y * K);
            Pic.Width = _src.PixelWidth * _s * K;
            Pic.Height = _src.PixelHeight * _s * K;

            Canvas.SetLeft(Bounds, (_x + _content.X * _s) * K);
            Canvas.SetTop(Bounds, (_y + _content.Y * _s) * K);
            Bounds.Width = Math.Max(1, _content.Width * _s * K);
            Bounds.Height = Math.Max(1, _content.Height * _s * K);

            double ox = ContentCentreX - CanvasSize / 2.0, oy = ContentCentreY - CanvasSize / 2.0;
            bool cx = Math.Abs(ox) < 0.5, cy = Math.Abs(oy) < 0.5;
            VGuide.StrokeThickness = cx ? 3 : 1.5;
            HGuide.StrokeThickness = cy ? 3 : 1.5;
            VGuide.StrokeDashArray = cx ? null : new DoubleCollection { 5, 4 };
            HGuide.StrokeDashArray = cy ? null : new DoubleCollection { 5, 4 };
            OffsetText.Text = cx && cy ? "Centred" : $"{Signed(ox)} across, {Signed(oy)} down from the centre";

            _syncing = true;
            SizeSlider.Value = Math.Max(SizeSlider.Minimum, Math.Min(SizeSlider.Maximum, Fill));
            _syncing = false;
            SizeText.Text = Math.Round(Fill) + "%";
        }

        static string Signed(double v) => (v >= 0 ? "+" : "−") + Math.Abs(Math.Round(v)) + " px";

        void BuildGrid()
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                const int cells = 16;
                for (int i = 1; i < cells; i++)
                {
                    double p = Math.Round(View * i / cells) + 0.5;
                    c.BeginFigure(new Point(p, 0), false, false); c.LineTo(new Point(p, View), true, false);
                    c.BeginFigure(new Point(0, p), false, false); c.LineTo(new Point(View, p), true, false);
                }
            }
            g.Freeze();
            GridLines.Data = g;
        }

        // ---------- mouse ----------

        void Stage_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_src == null) return;
            _dragging = true;
            _dragFrom = e.GetPosition(Stage);
            _dragX = _x;
            _dragY = _y;
            Stage.CaptureMouse();
            e.Handled = true;
        }

        void Stage_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;
            var p = e.GetPosition(Stage);
            _x = _dragX + (p.X - _dragFrom.X) / K;
            _y = _dragY + (p.Y - _dragFrom.Y) / K;
            if (SnapToggle.IsChecked == true && (Keyboard.Modifiers & ModifierKeys.Alt) == 0)
            {
                double ox = CanvasSize / 2.0 - ContentCentreX, oy = CanvasSize / 2.0 - ContentCentreY;
                if (Math.Abs(ox) * K < SnapDistance) _x += ox;
                if (Math.Abs(oy) * K < SnapDistance) _y += oy;
            }
            Layout();
        }

        void Stage_MouseUp(object sender, MouseButtonEventArgs e)
        {
            _dragging = false;
            Stage.ReleaseMouseCapture();
        }

        void Stage_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            SetFill(Math.Max(5, Math.Min(200, Fill * (e.Delta > 0 ? 1.05 : 1 / 1.05))));
            e.Handled = true;
        }

        // ---------- buttons and keys ----------

        void Centre_Click(object sender, RoutedEventArgs e) => Centre();
        void Fit_Click(object sender, RoutedEventArgs e) => Fit();
        void Reset_Click(object sender, RoutedEventArgs e) => Reset();

        void Nudge_Click(object sender, RoutedEventArgs e)
        {
            var parts = ((string)((FrameworkElement)sender).Tag).Split(',');
            double step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 16 : 2;
            Nudge(double.Parse(parts[0]) * step, double.Parse(parts[1]) * step);
        }

        void SizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_syncing || _src == null) return;
            SetFill(e.NewValue);
        }

        void Overlay_Changed(object sender, RoutedEventArgs e)
        {
            if (GridLines == null) return;
            var v = GridToggle.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            GridLines.Visibility = VGuide.Visibility = HGuide.Visibility = Bounds.Visibility = CentreDot.Visibility = v;
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            double step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 16 : 1;
            switch (e.Key)
            {
                case Key.Left: Nudge(-step, 0); break;
                case Key.Right: Nudge(step, 0); break;
                case Key.Up: Nudge(0, -step); break;
                case Key.Down: Nudge(0, step); break;
                case Key.OemPlus: case Key.Add: SetFill(Math.Min(200, Fill + 2)); break;
                case Key.OemMinus: case Key.Subtract: SetFill(Math.Max(5, Fill - 2)); break;
                case Key.C: Centre(); break;
                case Key.F: Fit(); break;
                case Key.Escape: Cancel_Click(this, null); break;
                case Key.S when (Keyboard.Modifiers & ModifierKeys.Control) != 0: Save_Click(this, null); break;
                default: base.OnPreviewKeyDown(e); return;
            }
            e.Handled = true;
        }

        void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        void Save_Click(object sender, RoutedEventArgs e)
        {
            if (_src == null) return;
            try
            {
                var visual = new DrawingVisual();
                RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
                using (var dc = visual.RenderOpen())
                    dc.DrawImage(_src, new Rect(_x, _y, _src.PixelWidth * _s, _src.PixelHeight * _s));
                var rtb = new RenderTargetBitmap(CanvasSize, CanvasSize, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(visual);

                var dir = Path.Combine(AppInfo.LocalDir, "Edited");
                Directory.CreateDirectory(dir);
                var path = Path.Combine(dir, $"{_name}-edited-{DateTime.Now:yyyyMMdd-HHmmss}.png");
                File.WriteAllBytes(path, ImageTools.EncodePng(rtb));
                SavedPath = path;
                DialogResult = true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Couldn't save the picture: " + ex.Message, "Edit picture", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }
}
