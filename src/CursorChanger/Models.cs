using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using RobloxCursorChanger.Core;

namespace RobloxCursorChanger
{
    public abstract class Observable : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected bool Set<T>(ref T field, T value, [CallerMemberName] string name = null)
        {
            if (Equals(field, value)) return false;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            return true;
        }

        protected void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public sealed class SlotModel : Observable
    {
        public SlotModel(CursorSlot slot) { Slot = slot; }

        public CursorSlot Slot { get; }
        public string Key => Slot.Key;
        public string DisplayName => Slot.DisplayName;
        public string Hint => Slot.Hint;

        string _sourcePath;
        public string SourcePath
        {
            get => _sourcePath;
            set { if (Set(ref _sourcePath, value)) { Raise(nameof(HasImage)); Raise(nameof(SourceLabel)); } }
        }

        public bool HasImage => !string.IsNullOrEmpty(_sourcePath);
        public string SourceLabel => HasImage ? System.IO.Path.GetFileName(_sourcePath) : "Roblox default";

        ImageSource _original;
        /// <summary>Roblox's own picture for this cursor, from this PC, or null if it couldn't be found.</summary>
        public ImageSource Original
        {
            get => _original;
            set { if (Set(ref _original, value)) Raise(nameof(HasOriginal)); }
        }
        public bool HasOriginal => _original != null;

        ImageSource _preview;
        public ImageSource Preview
        {
            get => _preview;
            set { if (Set(ref _preview, value)) UpdateHoverCursor(); }
        }

        System.Windows.Input.Cursor _hoverCursor;
        /// <summary>The picture as a real cursor at its final pixel size, for the "Try it" area. Null = Roblox's default.</summary>
        public System.Windows.Input.Cursor HoverCursor { get => _hoverCursor; private set => Set(ref _hoverCursor, value); }

        public string HoverSize => _preview is System.Windows.Media.Imaging.BitmapSource b
            ? $"{System.Math.Min(b.PixelWidth, CursorFactory.MaxSide)} × {System.Math.Min(b.PixelHeight, CursorFactory.MaxSide)} px"
            : "Roblox default";

        void UpdateHoverCursor()
        {
            var old = _hoverCursor;
            System.Windows.Input.Cursor next = null;
            if (_preview is System.Windows.Media.Imaging.BitmapSource b)
            {
                try { next = CursorFactory.FromBitmap(b); } catch { next = null; }
            }
            HoverCursor = next;
            Raise(nameof(HoverSize));
            old?.Dispose();
        }
    }

    public sealed class TargetModel : Observable
    {
        public TargetModel(LaunchTarget target, bool enabled)
        {
            Target = target;
            _isEnabled = enabled && target.IsAvailable;
        }

        public LaunchTarget Target { get; }
        public string Name => Target.IsNative ? "Roblox" : Target.Name;
        public bool IsAvailable => Target.IsAvailable;
        public bool IsCustom => Target.IsCustom;
        public string Warning => Target.Warning;
        public bool HasWarning => !string.IsNullOrEmpty(Target.Warning);

        public string Status => !Target.IsAvailable ? "Not found" : "Found";

        public string Detail
        {
            get
            {
                if (!Target.IsAvailable)
                    return Target.IsNative ? "Roblox Player isn't installed the normal way" : "No Roblox found in this folder";
                if (Target.ModsDir != null) return "Uses its Modifications folder, so it survives updates";
                return "Kept after updates by the helper";
            }
        }

        public string Paths
        {
            get
            {
                var lines = Target.PlayerVersionDirs.ToList();
                if (Target.ModsDir != null) lines.Insert(0, Target.ModsDir);
                return lines.Count == 0 ? Target.RootDir : string.Join("\n", lines);
            }
        }

        bool _isEnabled;
        public bool IsEnabled { get => _isEnabled; set => Set(ref _isEnabled, value); }
    }
}
