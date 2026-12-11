using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace RobloxCursorChanger.Shared
{
    /// <summary>
    /// Falling columns of glyphs for the 1x1x1x1 theme, smooth at any refresh rate and light on the CPU.
    /// <list type="bullet">
    /// <item>Each trail is drawn once and kept as a GPU texture (BitmapCache).</item>
    /// <item>Trails ride on a few speed lanes; a frame only moves the lanes (a handful of updates),
    /// by the real time since the last frame, in whole screen pixels so the glyphs stay sharp.</item>
    /// <item>Glyphs are built once; one trail is redrawn now and then to make them flicker.</item>
    /// <item>Runs at the screen's refresh rate while the window is in front, 30 times a second behind
    /// other windows (for example while you play), and stops when hidden or minimised.</item>
    /// </list>
    /// </summary>
    public sealed class CodeRain : FrameworkElement
    {
        const string Glyphs = "01x1x1x1x0110ｱｲｳｴｵｶｷｸｹｺｻｼｽｾｿﾀﾁﾂﾃﾄ4D∞#$%&";
        const double Cell = 18;
        const double TextSize = 14;
        const double FlickerEvery = 0.12;             // seconds between glyph swaps (one trail each time)
        const int LaneCount = 8;

        static readonly Typeface Face = new Typeface(new FontFamily("Consolas, MS Gothic"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

        readonly Random _rnd = new Random(1111);
        readonly VisualCollection _children;
        readonly Lane[] _lanes = new Lane[LaneCount];
        readonly List<Trail> _trails = new List<Trail>();
        readonly Dictionary<int, Drawing> _glyphs = new Dictionary<int, Drawing>();   // key: glyph * 3 + shade
        bool _running, _fast;
        readonly System.Windows.Threading.DispatcherTimer _slow = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(25),     // about 30 a second with the Windows timer
        };
        readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
        TimeSpan _last = TimeSpan.Zero;
        double _flicker;
        Color _green = Colors.Lime, _red = Colors.Red;
        Window _window;

        /// <summary>Frames drawn so far (for measuring).</summary>
        public long Frames { get; private set; }

        sealed class Lane
        {
            public ContainerVisual Visual;
            public TranslateTransform Move;
            public double Offset, Speed;              // Offset in DIPs (grows forever); Speed in DIPs per second
            public long Px = long.MinValue;           // last on-screen offset in device pixels
        }

        sealed class Trail
        {
            public DrawingVisual Visual;
            public TranslateTransform Place;          // position inside its lane
            public Lane Lane;
            public int Length, Column;
            public int[] Glyph;
            public double Top => Lane.Offset + Place.Y;   // top of the trail on screen, in DIPs
        }

        public CodeRain()
        {
            _children = new VisualCollection(this);     // first: setting properties can already ask for the children
            IsHitTestVisible = false;
            ClipToBounds = true;                         // trails start above the top and leave past the bottom
            for (int i = 0; i < LaneCount; i++)
            {
                var move = new TranslateTransform();
                // Spread the old pace (0.25-0.85 cells every 70 ms) over the lanes.
                double speed = (0.25 + 0.6 * i / (LaneCount - 1)) * Cell / 0.07;
                _lanes[i] = new Lane { Move = move, Speed = speed, Visual = new ContainerVisual { Transform = move } };
                _children.Add(_lanes[i].Visual);
            }
            _slow.Tick += (s, e) => Step(_clock.Elapsed);
            Loaded += (s, e) => { HookWindow(); ReadColours(); UpdateRunning(); };
            Unloaded += (s, e) => { Stop(); UnhookWindow(); };
            IsVisibleChanged += (s, e) => UpdateRunning();
        }

        protected override int VisualChildrenCount => _children.Count;
        protected override Visual GetVisualChild(int index) => _children[index];

        // ---------- lifetime ----------

        void HookWindow()
        {
            _window = Window.GetWindow(this);
            if (_window != null)
            {
                _window.StateChanged += OnWindowState;
                _window.Activated += OnWindowState;
                _window.Deactivated += OnWindowState;
            }
            ThemeManager.Changed += OnThemeChanged;
        }

        void UnhookWindow()
        {
            if (_window != null)
            {
                _window.StateChanged -= OnWindowState;
                _window.Activated -= OnWindowState;
                _window.Deactivated -= OnWindowState;
            }
            ThemeManager.Changed -= OnThemeChanged;
            _window = null;
        }

        void OnWindowState(object sender, EventArgs e) => UpdateRunning();

        void OnThemeChanged(object sender, EventArgs e)
        {
            ReadColours();
            _glyphs.Clear();
            foreach (var t in _trails) Draw(t);
        }

        void UpdateRunning()
        {
            bool show = IsLoaded && IsVisible && (_window == null || _window.WindowState != WindowState.Minimized);
            bool fast = _window == null || _window.IsActive;
            if (!show) { Stop(); return; }
            if (_running && fast == _fast) return;
            Stop();
            _running = true;
            _fast = fast;
            _last = TimeSpan.Zero;
            if (fast) CompositionTarget.Rendering += OnFrame;
            else _slow.Start();
        }

        void Stop()
        {
            if (!_running) return;
            _running = false;
            CompositionTarget.Rendering -= OnFrame;
            _slow.Stop();
        }

        void ReadColours()
        {
            _green = (TryFindResource("Yellow") as SolidColorBrush)?.Color ?? Colors.Lime;
            _red = (TryFindResource("Pink") as SolidColorBrush)?.Color ?? Colors.Red;
        }

        // ---------- trails ----------

        protected override Size ArrangeOverride(Size finalSize)
        {
            int want = Math.Max(1, (int)(finalSize.Width / Cell));
            while (_trails.Count < want) AddTrail(_trails.Count, finalSize.Height);
            while (_trails.Count > want)
            {
                var t = _trails[_trails.Count - 1];
                t.Lane.Visual.Children.Remove(t.Visual);
                _trails.RemoveAt(_trails.Count - 1);
            }
            return finalSize;
        }

        void AddTrail(int column, double height)
        {
            var place = new TranslateTransform(column * Cell + 2, 0);
            var t = new Trail
            {
                Column = column,
                Place = place,
                Visual = new DrawingVisual { Transform = place, CacheMode = new BitmapCache { SnapsToDevicePixels = true } },
            };
            _trails.Add(t);
            Reset(t, height, anywhere: true);
        }

        /// <summary>Gives a trail a new length, glyphs and lane, and puts it back above the top (or anywhere, at the start).</summary>
        void Reset(Trail t, double height, bool anywhere)
        {
            var lane = _lanes[_rnd.Next(LaneCount)];
            if (t.Lane != lane)
            {
                t.Lane?.Visual.Children.Remove(t.Visual);
                lane.Visual.Children.Add(t.Visual);
                t.Lane = lane;
            }
            t.Length = 6 + _rnd.Next(0, 18);
            double strip = t.Length * Cell;
            double top = anywhere ? _rnd.NextDouble() * (height + strip) - strip : -strip - _rnd.Next(0, 20) * Cell;
            t.Place.Y = top - lane.Offset;
            t.Glyph = new int[t.Length];
            for (int k = 0; k < t.Length; k++) t.Glyph[k] = _rnd.Next(Glyphs.Length);
            Draw(t);
        }

        /// <summary>Draws a trail: the bright head at the bottom, fading towards the top.</summary>
        void Draw(Trail t)
        {
            using (var dc = t.Visual.RenderOpen())
            {
                for (int k = 0; k < t.Length; k++)                         // k = 0 is the head
                {
                    double fade = 1.0 - (double)k / t.Length;
                    int shade = k == 0 ? 0 : ((t.Column * 7 + k) % 23 == 0 ? 2 : 1);
                    dc.PushOpacity(k == 0 ? 0.55 : 0.30 * fade);
                    dc.PushTransform(new TranslateTransform(0, (t.Length - 1 - k) * Cell));
                    dc.DrawDrawing(GetGlyph(t.Glyph[k], shade));
                    dc.Pop();
                    dc.Pop();
                }
            }
        }

        Drawing GetGlyph(int glyph, int shade)
        {
            int key = glyph * 3 + shade;
            if (_glyphs.TryGetValue(key, out var d)) return d;
            var brush = new SolidColorBrush(shade == 0 ? Color.FromRgb(0xD8, 0xFF, 0xD8) : shade == 2 ? _red : _green);
            brush.Freeze();
            var ft = new FormattedText(Glyphs[glyph].ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, TextSize, brush,
                                       VisualTreeHelper.GetDpi(this).PixelsPerDip);
            var group = new DrawingGroup();
            using (var dc = group.Open()) dc.DrawText(ft, new Point(0, 0));
            group.Freeze();
            _glyphs[key] = group;
            return group;
        }

        // ---------- frames ----------

        void OnFrame(object sender, EventArgs e) => Step(((RenderingEventArgs)e).RenderingTime);

        void Step(TimeSpan now)
        {
            if (now == _last) return;                                    // WPF can raise this twice for one frame
            double dt = _last == TimeSpan.Zero ? 0 : Math.Min(0.1, (now - _last).TotalSeconds);
            _last = now;
            Frames++;

            double scale = VisualTreeHelper.GetDpi(this).DpiScaleY;
            foreach (var lane in _lanes)
            {
                lane.Offset += lane.Speed * dt;
                // Move in whole screen pixels: glyphs stay sharp, and a lane that hasn't moved a full pixel costs nothing.
                long px = (long)Math.Round(lane.Offset * scale);
                if (px == lane.Px) continue;
                lane.Px = px;
                lane.Move.Y = px / scale;
            }

            double h = ActualHeight;
            foreach (var t in _trails)
                if (t.Top > h) Reset(t, h, anywhere: false);

            _flicker += dt;
            if (_flicker >= FlickerEvery && _trails.Count > 0)
            {
                _flicker = 0;
                var t = _trails[_rnd.Next(_trails.Count)];
                t.Glyph[_rnd.Next(t.Length)] = _rnd.Next(Glyphs.Length);
                Draw(t);
            }
        }
    }
}
