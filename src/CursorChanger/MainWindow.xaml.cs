using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using RobloxCursorChanger.Core;
using RobloxCursorChanger.Shared;

namespace RobloxCursorChanger
{
    public partial class MainWindow : Window
    {
        const string PictureFilter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp;*.gif|All files|*.*";

        readonly ObservableCollection<SlotModel> _slots = new ObservableCollection<SlotModel>();
        readonly ObservableCollection<TargetModel> _targets = new ObservableCollection<TargetModel>();
        readonly Dictionary<string, BitmapSource> _sourceCache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        readonly AppSettings _settings;
        readonly bool _loading = true;

        ReleaseInfo _update;
        SlotModel _idSlot;            // null while the ID popup is for "all four"
        CancellationTokenSource _fetchCts;
        TaskCompletionSource<bool> _confirm;

        enum Tone { Ok, Info, Warn, Error }

        public MainWindow()
        {
            InitializeComponent();
            _settings = AppSettings.Load();

            foreach (var slot in CursorSlot.All)
            {
                var model = new SlotModel(slot);
                if (_settings.Slots.TryGetValue(slot.Key, out var path) && File.Exists(path)) model.SourcePath = path;
                _slots.Add(model);
            }
            SlotsList.ItemsSource = _slots;
            TryList.ItemsSource = _slots;
            TargetsList.ItemsSource = _targets;

            VersionText.Text = "v" + AppInfo.VersionText;
            (_settings.Size == 32 ? Size32 : _settings.Size == 128 ? Size128 : _settings.Size == 0 ? SizeOriginal : Size64).IsChecked = true;
            ScaleSlider.Value = _settings.Scale;
            ScaleText.Text = _settings.Scale + "%";
            ScaleSlider.IsEnabled = _settings.Size != 0;
            KeepToggle.IsChecked = _settings.KeepAfterUpdates;
            UpdatesToggle.IsChecked = _settings.CheckForUpdates;
            StyleToggle.IsChecked = _settings.CharacterStyle;
            SyncThemeControls();

            _loading = false;
            RefreshPreviews();
            RefreshPresets();
            Loaded += OnLoaded;
            StateChanged += (s, e) => MaxHeight = SystemParameters.WorkArea.Height + 12; // keep a maximised borderless window off the taskbar
        }

        async void OnLoaded(object sender, RoutedEventArgs e)
        {
            await RefreshTargetsAsync();
            if (_settings.KeepAfterUpdates && CursorApplier.HasApplied)
            {
                InstallHelper.SetRunAtLogin(true, BackgroundHelper.CurrentExe);
                BackgroundHelper.EnsureStarted();
            }
            if (_settings.CheckForUpdates) await CheckUpdatesAsync(manual: false);
        }

        // ---------- status ----------

        Tone _lastTone = Tone.Info;

        void SetStatus(string text, Tone tone = Tone.Info)
        {
            _lastTone = tone;
            StatusText.Text = text;
            StatusDot.Fill = (Brush)FindResource(tone == Tone.Ok ? "Lime" : tone == Tone.Error ? "Pink" : tone == Tone.Warn ? "Yellow" : "Cyan");
        }

        void SetBusy(bool busy)
        {
            ApplyButton.IsEnabled = !busy;
            RestoreButton.IsEnabled = !busy;
            Mouse.OverrideCursor = busy ? Cursors.Wait : null;
        }

        // ---------- cursor slots ----------

        BitmapSource GetSource(string path)
        {
            var key = path + "|" + File.GetLastWriteTimeUtc(path).Ticks;
            if (!_sourceCache.TryGetValue(key, out var bmp))
            {
                bmp = ImageTools.Load(path);
                _sourceCache[key] = bmp;
            }
            return bmp;
        }

        void RefreshPreviews(SlotModel only = null)
        {
            foreach (var slot in only != null ? new[] { only } : _slots.ToArray())
            {
                if (!slot.HasImage) { slot.Preview = null; continue; }
                try
                {
                    var src = GetSource(slot.SourcePath);
                    slot.Preview = ImageTools.Render(src, _settings.Size, _settings.Scale / 100.0);
                }
                catch
                {
                    slot.Preview = null;
                    SetStatus($"Couldn't open {Path.GetFileName(slot.SourcePath)}. Is it a picture?", Tone.Error);
                }
            }
        }

        void SetSlot(SlotModel slot, string path)
        {
            if (path != null)
            {
                try { GetSource(path); }
                catch
                {
                    SetStatus($"Couldn't open {Path.GetFileName(path)}. Use a PNG or JPG picture.", Tone.Error);
                    return;
                }
            }
            slot.SourcePath = path;
            if (path == null) _settings.Slots.Remove(slot.Key);
            else _settings.Slots[slot.Key] = path;
            _settings.Save();
            RefreshPreviews(slot);
        }

        static SlotModel SlotOf(object sender) => (sender as FrameworkElement)?.DataContext as SlotModel;

        string PickPicture(string title)
        {
            var dlg = new OpenFileDialog { Title = title, Filter = PictureFilter };
            return dlg.ShowDialog(this) == true ? dlg.FileName : null;
        }

        void SlotFile_Click(object sender, RoutedEventArgs e)
        {
            var slot = SlotOf(sender);
            var path = slot == null ? null : PickPicture($"Pick a picture for {slot.DisplayName}");
            if (path == null) return;
            SetSlot(slot, path);
            SetStatus($"{slot.DisplayName} set to {Path.GetFileName(path)}. Press Apply cursors when you're ready.");
        }

        void SlotClear_Click(object sender, RoutedEventArgs e)
        {
            var slot = SlotOf(sender);
            if (slot == null) return;
            SetSlot(slot, null);
            SetStatus($"{slot.DisplayName} goes back to Roblox's default when you apply.");
        }

        void SlotId_Click(object sender, RoutedEventArgs e) => OpenIdPopup(SlotOf(sender));

        void SlotEdit_Click(object sender, RoutedEventArgs e)
        {
            var slot = SlotOf(sender);
            if (slot == null || !slot.HasImage) return;
            ImageEditorWindow editor;
            try { editor = new ImageEditorWindow(slot.SourcePath, slot.DisplayName) { Owner = this }; }
            catch
            {
                SetStatus($"Couldn't open {Path.GetFileName(slot.SourcePath)} for editing.", Tone.Error);
                return;
            }
            if (editor.ShowDialog() == true && editor.SavedPath != null)
            {
                SetSlot(slot, editor.SavedPath);
                SetStatus($"{slot.DisplayName} updated. Press Apply cursors when you're ready.", Tone.Ok);
            }
        }

        // ---------- swapping pictures between cursors ----------

        const string SlotDragFormat = "RobloxCursorChanger.SlotKey";
        Point _thumbDown;
        bool _thumbPressed, _thumbDragged;

        void Thumb_MouseDown(object sender, MouseButtonEventArgs e)
        {
            _thumbDown = e.GetPosition(this);
            _thumbPressed = true;
            _thumbDragged = false;
        }

        void Thumb_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_thumbPressed || e.LeftButton != MouseButtonState.Pressed) return;
            var slot = SlotOf(sender);
            if (slot == null || !slot.HasImage) return;
            var d = e.GetPosition(this) - _thumbDown;
            if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            _thumbDragged = true;
            _thumbPressed = false;
            DragDrop.DoDragDrop((DependencyObject)sender, new DataObject(SlotDragFormat, slot.Key), DragDropEffects.Move);
        }

        void Thumb_MouseUp(object sender, MouseButtonEventArgs e)
        {
            bool click = _thumbPressed && !_thumbDragged;
            _thumbPressed = false;
            if (click) SlotEdit_Click(sender, e);
        }

        /// <summary>Swaps the pictures of two cursors (a move when the other one is empty).</summary>
        void SwapSlots(SlotModel from, SlotModel to)
        {
            if (from == null || to == null || from == to) return;
            string a = from.SourcePath, b = to.SourcePath;
            SetSlot(to, a);
            SetSlot(from, b);
            SetStatus(b == null
                ? $"Moved the picture from {from.DisplayName} to {to.DisplayName}. Press Apply cursors when you're ready."
                : $"Swapped {from.DisplayName} and {to.DisplayName}. Press Apply cursors when you're ready.", Tone.Ok);
        }

        void Slot_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            var slot = SlotOf(sender);
            var menu = ((FrameworkElement)sender).ContextMenu;
            if (slot == null || menu == null) { e.Handled = true; return; }
            menu.Items.Clear();
            foreach (var other in _slots.Where(s => s != slot))
            {
                if (!slot.HasImage && !other.HasImage) continue;
                var target = other;
                string header = !other.HasImage ? $"Move to {other.DisplayName}"
                              : !slot.HasImage ? $"Take {other.DisplayName}'s picture"
                              : $"Swap with {other.DisplayName}";
                var item = new MenuItem { Header = header };
                item.Click += (s, a) => SwapSlots(slot, target);
                menu.Items.Add(item);
            }
            if (slot.HasImage)
            {
                menu.Items.Add(new Separator());
                var edit = new MenuItem { Header = "Edit picture…" };
                edit.Click += (s, a) => SlotEdit_Click(sender, a);
                menu.Items.Add(edit);
                var clear = new MenuItem { Header = "Back to Roblox's default" };
                clear.Click += (s, a) => SlotClear_Click(sender, a);
                menu.Items.Add(clear);
            }
            if (menu.Items.Count == 0) e.Handled = true;
        }

        void Slot_DragOver(object sender, DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(SlotDragFormat) ? DragDropEffects.Move
                      : e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        void Slot_Drop(object sender, DragEventArgs e)
        {
            var slot = SlotOf(sender);
            if (slot != null && e.Data.GetData(SlotDragFormat) is string key)
            {
                SwapSlots(_slots.FirstOrDefault(s => s.Key == key), slot);
                return;
            }
            if (slot != null && e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
            {
                SetSlot(slot, files[0]);
                if (slot.SourcePath == files[0]) SetStatus($"{slot.DisplayName} set to {Path.GetFileName(files[0])}.");
            }
        }

        void FileToAll_Click(object sender, RoutedEventArgs e)
        {
            var path = PickPicture("Pick one picture for all four cursors");
            if (path == null) return;
            foreach (var s in _slots) SetSlot(s, path);
            SetStatus($"All four cursors set to {Path.GetFileName(path)}.");
        }

        void IdToAll_Click(object sender, RoutedEventArgs e) => OpenIdPopup(null);

        void ClearAll_Click(object sender, RoutedEventArgs e)
        {
            foreach (var s in _slots) SetSlot(s, null);
            SetStatus("All four go back to Roblox's default when you apply.");
        }

        // ---------- Roblox ID popup ----------

        void OpenIdPopup(SlotModel slot)
        {
            _idSlot = slot;
            IdTitle.Text = slot == null ? "Get one cursor for all four" : $"Get the {slot.DisplayName} cursor from Roblox";
            IdBox.Text = "";
            IdError.Visibility = Visibility.Collapsed;
            IdBusy.Visibility = Visibility.Collapsed;
            IdFetchButton.IsEnabled = true;
            IdOverlay.Visibility = Visibility.Visible;
            Dispatcher.BeginInvoke(new Action(() => IdBox.Focus()), System.Windows.Threading.DispatcherPriority.Input);
        }

        void CloseIdPopup()
        {
            _fetchCts?.Cancel();
            IdOverlay.Visibility = Visibility.Collapsed;
        }

        void IdCancel_Click(object sender, RoutedEventArgs e) => CloseIdPopup();

        void IdBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) IdFetch_Click(sender, e);
            else if (e.Key == Key.Escape) CloseIdPopup();
        }

        async void IdFetch_Click(object sender, RoutedEventArgs e)
        {
            if (!IdFetchButton.IsEnabled) return;
            IdFetchButton.IsEnabled = false;
            IdError.Visibility = Visibility.Collapsed;
            IdBusy.Visibility = Visibility.Visible;
            _fetchCts = new CancellationTokenSource();
            try
            {
                var asset = await AssetFetcher.FetchAsync(IdBox.Text, _fetchCts.Token);
                if (IdOverlay.Visibility != Visibility.Visible) return; // cancelled meanwhile
                if (_idSlot == null) foreach (var s in _slots) SetSlot(s, asset.FilePath);
                else SetSlot(_idSlot, asset.FilePath);
                IdOverlay.Visibility = Visibility.Collapsed;
                SetStatus($"Got \"{asset.Name}\" ({asset.Id}) from Roblox. Press Apply cursors to use it.", Tone.Ok);
            }
            catch (OperationCanceledException) { }
            catch (AssetFetchException ex) { ShowIdError(ex.Message); }
            catch (Exception ex) { ShowIdError("Download failed: " + ex.Message); }
            finally
            {
                IdBusy.Visibility = Visibility.Collapsed;
                IdFetchButton.IsEnabled = true;
            }
        }

        void ShowIdError(string message)
        {
            IdError.Text = message;
            IdError.Visibility = Visibility.Visible;
        }

        // ---------- size ----------

        void Size_Checked(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _settings.Size = int.Parse((string)((FrameworkElement)sender).Tag);
            ScaleSlider.IsEnabled = _settings.Size != 0;
            _settings.Save();
            RefreshPreviews();
        }

        void Scale_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (ScaleText == null) return;
            ScaleText.Text = (int)e.NewValue + "%";
            if (_loading) return;
            _settings.Scale = (int)e.NewValue;
            _settings.Save();
            RefreshPreviews();
        }

        // ---------- targets ----------

        async Task RefreshTargetsAsync()
        {
            var custom = _settings.CustomLaunchers.ToList();
            var found = await Task.Run(() => LauncherDetector.Detect(custom));
            foreach (var t in _targets) t.PropertyChanged -= Target_PropertyChanged;
            _targets.Clear();
            foreach (var t in found)
            {
                var model = new TargetModel(t, !_settings.DisabledTargets.Contains(t.Id));
                model.PropertyChanged += Target_PropertyChanged;
                _targets.Add(model);
            }
            await LoadOriginalsAsync(found);
            bool any = _targets.Any(t => t.IsAvailable);
            NoTargetsText.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
            if (!any) SetStatus("No Roblox found yet. Install Roblox or open your launcher once, then press Rescan.", Tone.Warn);
            else
            {
                var names = string.Join(", ", _targets.Where(t => t.IsAvailable).Select(t => t.Name));
                SetStatus($"Found {names}.");
            }
        }

        /// <summary>Finds Roblox's own picture for each cursor on this PC, to show next to the custom one.</summary>
        async Task LoadOriginalsAsync(IList<LaunchTarget> targets)
        {
            foreach (var slot in _slots)
            {
                var s = slot.Slot;
                var image = await Task.Run(() =>
                {
                    var path = CursorApplier.FindOriginal(s, targets);
                    try { return path == null ? null : ImageTools.TrimToVisible(ImageTools.Load(path), 2); } catch { return null; }
                });
                slot.Original = image;
            }
        }

        void Target_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(TargetModel.IsEnabled) || !(sender is TargetModel t)) return;
            _settings.DisabledTargets.Remove(t.Target.Id);
            if (!t.IsEnabled) _settings.DisabledTargets.Add(t.Target.Id);
            _settings.Save();
        }

        async void Rescan_Click(object sender, RoutedEventArgs e) => await RefreshTargetsAsync();

        async void AddLauncher_Click(object sender, RoutedEventArgs e)
        {
            string dir;
            using (var dlg = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = "Pick your launcher's folder (the one with Versions or Modifications inside), or a Roblox version folder.",
                SelectedPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                ShowNewFolderButton = false,
            })
            {
                if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                dir = dlg.SelectedPath;
            }

            var probe = await Task.Run(() => LauncherDetector.ProbeCustom(dir));
            if (!probe.IsAvailable)
            {
                SetStatus($"No Roblox found in {dir}. Pick the folder that has Versions or Modifications inside, or a version folder with RobloxPlayerBeta.exe.", Tone.Warn);
                return;
            }
            if (!_settings.CustomLaunchers.Any(d => d.Equals(dir, StringComparison.OrdinalIgnoreCase))) _settings.CustomLaunchers.Add(dir);
            _settings.DisabledTargets.Remove(probe.Id);
            _settings.Save();
            await RefreshTargetsAsync();
            SetStatus($"Added {probe.Name}. It's turned on under Where to apply.", Tone.Ok);
        }

        async void RemoveLauncher_Click(object sender, RoutedEventArgs e)
        {
            if (!((sender as FrameworkElement)?.DataContext is TargetModel t)) return;
            _settings.CustomLaunchers.RemoveAll(d => d.TrimEnd('\\').Equals(t.Target.RootDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
            _settings.Save();
            await RefreshTargetsAsync();
            SetStatus($"Removed {t.Name} from the list.");
        }

        // ---------- apply / restore ----------

        async void Apply_Click(object sender, RoutedEventArgs e)
        {
            var targets = _targets.Where(t => t.IsEnabled && t.IsAvailable).Select(t => t.Target).ToList();
            if (targets.Count == 0) { SetStatus("Turn on at least one place under Where to apply.", Tone.Warn); return; }
            var chosen = _slots.Where(s => s.Preview is BitmapSource).ToList();
            if (chosen.Count == 0) { SetStatus("Pick at least one cursor first.", Tone.Warn); return; }

            var pngs = chosen.ToDictionary(s => s.Key, s => ImageTools.EncodePng((BitmapSource)s.Preview));
            SetBusy(true);
            SetStatus("Applying...");
            try
            {
                var report = await Task.Run(() => CursorApplier.Apply(pngs, targets));
                if (_settings.KeepAfterUpdates)
                {
                    InstallHelper.SetRunAtLogin(true, BackgroundHelper.CurrentExe);
                    BackgroundHelper.EnsureStarted();
                }
                ShowReport(report, $"Done! {chosen.Count} cursor{(chosen.Count == 1 ? "" : "s")} applied to");
            }
            catch (Exception ex) { SetStatus("Couldn't apply: " + ex.Message, Tone.Error); }
            finally { SetBusy(false); }
        }

        async void Restore_Click(object sender, RoutedEventArgs e)
        {
            if (!await ConfirmAsync("Restore defaults?", "This puts Roblox's own cursors back everywhere this app changed them. Your pictures and presets stay.", "Restore")) return;
            SetBusy(true);
            try
            {
                var targets = _targets.Where(t => t.IsAvailable).Select(t => t.Target).ToList();
                var report = await Task.Run(() => CursorApplier.RestoreDefaults(targets));
                ShowReport(report, "Roblox's default cursors are back in");
            }
            catch (Exception ex) { SetStatus("Couldn't restore: " + ex.Message, Tone.Error); }
            finally { SetBusy(false); }
        }

        void ShowReport(ApplyReport report, string lead)
        {
            if (report.Errors.Count > 0)
            {
                var more = report.Errors.Count > 1 ? $" (+{report.Errors.Count - 1} more)" : "";
                SetStatus(report.Errors[0] + more, Tone.Error);
                return;
            }
            var where = report.Targets.Count == 0 ? "Roblox" : string.Join(", ", report.Targets);
            var tail = LauncherDetector.IsRobloxRunning() ? " Rejoin your game to see the change." : " Open Roblox to see them.";
            SetStatus($"{lead} {where}.{tail}", Tone.Ok);
        }

        // ---------- presets ----------

        void RefreshPresets(string select = null)
        {
            var names = PresetStore.List();
            PresetList.ItemsSource = names;
            NoPresetsText.Visibility = names.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (select != null) PresetList.SelectedItem = names.FirstOrDefault(n => n.Equals(select, StringComparison.OrdinalIgnoreCase));
        }

        void PresetList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (PresetList.SelectedItem is string name) PresetName.Text = name;
        }

        void PresetList_DoubleClick(object sender, MouseButtonEventArgs e) => PresetLoad_Click(sender, e);

        async void PresetSave_Click(object sender, RoutedEventArgs e)
        {
            var name = PresetName.Text.Trim();
            if (name.Length == 0) { SetStatus("Type a name for the preset first.", Tone.Warn); PresetName.Focus(); return; }
            if (!_slots.Any(s => s.HasImage)) { SetStatus("Pick at least one cursor before saving a preset.", Tone.Warn); return; }
            if (PresetStore.Exists(name) && !await ConfirmAsync("Replace preset?", $"A preset called \"{name}\" already exists. Replace it?", "Replace")) return;
            try
            {
                PresetStore.Save(name, _slots.ToDictionary(s => s.Key, s => s.SourcePath), _settings.Size, _settings.Scale);
                RefreshPresets(name);
                SetStatus($"Saved preset \"{name}\".", Tone.Ok);
            }
            catch (Exception ex) { SetStatus("Couldn't save preset: " + ex.Message, Tone.Error); }
        }

        void PresetLoad_Click(object sender, RoutedEventArgs e)
        {
            if (!(PresetList.SelectedItem is string name)) { SetStatus("Pick a preset in the list first.", Tone.Warn); return; }
            try
            {
                var info = PresetStore.Load(name, out var paths);
                foreach (var s in _slots) SetSlot(s, paths.TryGetValue(s.Key, out var p) ? p : null);
                var sizeButton = info.Size == 32 ? Size32 : info.Size == 128 ? Size128 : info.Size == 0 ? SizeOriginal : Size64;
                sizeButton.IsChecked = true;
                ScaleSlider.Value = Math.Max(10, Math.Min(100, info.Scale));
                RefreshPreviews();
                SetStatus($"Loaded \"{name}\". Press Apply cursors to use it.", Tone.Ok);
            }
            catch (Exception ex) { SetStatus("Couldn't load preset: " + ex.Message, Tone.Error); }
        }

        async void PresetDelete_Click(object sender, RoutedEventArgs e)
        {
            if (!(PresetList.SelectedItem is string name)) { SetStatus("Pick a preset in the list first.", Tone.Warn); return; }
            if (!await ConfirmAsync("Delete preset?", $"Delete \"{name}\"? This can't be undone.", "Delete")) return;
            try
            {
                PresetStore.Delete(name);
                PresetName.Text = "";
                RefreshPresets();
                SetStatus($"Deleted \"{name}\".");
            }
            catch (Exception ex) { SetStatus("Couldn't delete preset: " + ex.Message, Tone.Error); }
        }

        void OpenPresets_Click(object sender, RoutedEventArgs e)
        {
            Directory.CreateDirectory(PresetStore.Root);
            Process.Start("explorer.exe", $"\"{PresetStore.Root}\"");
        }

        // ---------- options ----------

        void KeepToggle_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _settings.KeepAfterUpdates = KeepToggle.IsChecked == true;
            _settings.Save();
            if (_settings.KeepAfterUpdates)
            {
                if (CursorApplier.HasApplied)
                {
                    InstallHelper.SetRunAtLogin(true, BackgroundHelper.CurrentExe);
                    BackgroundHelper.EnsureStarted();
                }
                SetStatus("Your cursors will be put back after Roblox updates.", Tone.Ok);
            }
            else
            {
                InstallHelper.SetRunAtLogin(false, BackgroundHelper.CurrentExe); // the helper also sees the setting and quits
                SetStatus("Turned off. After a Roblox update, open this app and press Apply again.");
            }
        }

        async void UpdatesToggle_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _settings.CheckForUpdates = UpdatesToggle.IsChecked == true;
            _settings.Save();
            if (_settings.CheckForUpdates) await CheckUpdatesAsync(manual: false);
        }

        void StyleToggle_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _settings.CharacterStyle = StyleToggle.IsChecked == true;
            _settings.Save();
            ThemeManager.CharacterStyle = _settings.CharacterStyle;
            ThemeManager.Apply(_settings.ThemeMode);
            SyncThemeControls();
            RefreshTargetsVisuals();
        }

        // ---------- light / dark ----------

        public void SyncThemeControls()
        {
            var m = _settings.ThemeMode;
            var pill = m == ThemeManager.Dark ? ThemeDark : m == ThemeManager.Light ? ThemeLight
                     : m == ThemeManager.OneX ? Theme1x : m == ThemeManager.Sixer ? ThemeSixer : ThemeAuto;
            if (pill.IsChecked != true) pill.IsChecked = true;
            ThemeGlyph.Text = ThemeManager.IsDark ? "☀" : "☾";
            ThemeButton.ToolTip = ThemeManager.IsDark ? "Switch to light mode" : "Switch to dark mode";
        }

        void SetThemeMode(string mode)
        {
            _settings.ThemeMode = mode;
            _settings.Save();
            ThemeManager.Apply(mode);
            SyncThemeControls();
            RefreshTargetsVisuals();
        }

        void Theme_Checked(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            var mode = (string)((FrameworkElement)sender).Tag;
            if (mode != _settings.ThemeMode) SetThemeMode(mode);
        }

        void ThemeQuick_Click(object sender, RoutedEventArgs e) =>
            SetThemeMode(ThemeManager.IsDark ? ThemeManager.Light : ThemeManager.Dark);

        void RefreshTargetsVisuals()
        {
            // The status dot colour is set from code, so repaint it with the new palette.
            SetStatus(StatusText.Text, _lastTone);
        }

        // ---------- app updates ----------

        async void CheckUpdates_Click(object sender, RoutedEventArgs e) => await CheckUpdatesAsync(manual: true);

        async Task CheckUpdatesAsync(bool manual)
        {
            CheckUpdatesButton.IsEnabled = false;
            try
            {
                var info = await UpdateChecker.GetLatestAsync();
                if (UpdateChecker.IsNewer(info))
                {
                    _update = info;
                    UpdateButton.Content = $"Update to v{info.Version.ToString(3)}";
                    UpdateButton.Visibility = Visibility.Visible;
                    SetStatus($"Version {info.Version.ToString(3)} is out! Press the yellow Update button.", Tone.Warn);
                }
                else if (manual) SetStatus($"You have the newest version (v{AppInfo.VersionText}).", Tone.Ok);
            }
            catch (Exception ex)
            {
                if (manual) SetStatus("Couldn't check for updates: " + ex.Message, Tone.Error);
            }
            finally { CheckUpdatesButton.IsEnabled = true; }
        }

        async void Update_Click(object sender, RoutedEventArgs e)
        {
            if (_update == null) return;
            var notes = (_update.Notes ?? "").Trim();
            if (notes.Length > 400) notes = notes.Substring(0, 400) + "...";
            var body = $"Update from v{AppInfo.VersionText} to v{_update.Version.ToString(3)}?" + (notes.Length > 0 ? "\n\nWhat's new:\n" + notes : "");
            if (!await ConfirmAsync("Update the app?", body, "Update now")) return;

            if (string.IsNullOrEmpty(_update.SetupUrl))
            {
                Process.Start(new ProcessStartInfo(_update.PageUrl) { UseShellExecute = true });
                return;
            }
            SetBusy(true);
            UpdateButton.IsEnabled = false;
            SetStatus("Downloading the update...");
            try
            {
                var setup = await UpdateChecker.DownloadSetupAsync(_update);
                Process.Start(new ProcessStartInfo(setup, "/update") { UseShellExecute = true });
                Application.Current.Shutdown();
            }
            catch (Exception ex)
            {
                SetStatus("Update failed: " + ex.Message + " You can download it from GitHub instead.", Tone.Error);
                UpdateButton.IsEnabled = true;
            }
            finally { SetBusy(false); }
        }

        // ---------- confirm popup ----------

        Task<bool> ConfirmAsync(string title, string body, string yes)
        {
            _confirm?.TrySetResult(false);
            _confirm = new TaskCompletionSource<bool>();
            ConfirmTitle.Text = title;
            ConfirmBody.Text = body;
            ConfirmYes.Content = yes;
            ConfirmOverlay.Visibility = Visibility.Visible;
            return _confirm.Task;
        }

        void ConfirmYes_Click(object sender, RoutedEventArgs e) => EndConfirm(true);
        void ConfirmNo_Click(object sender, RoutedEventArgs e) => EndConfirm(false);

        void EndConfirm(bool result)
        {
            ConfirmOverlay.Visibility = Visibility.Collapsed;
            _confirm?.TrySetResult(result);
        }

        // ---------- window ----------

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                if (ConfirmOverlay.Visibility == Visibility.Visible) { EndConfirm(false); e.Handled = true; }
                else if (IdOverlay.Visibility == Visibility.Visible) { CloseIdPopup(); e.Handled = true; }
            }
            base.OnKeyDown(e);
        }

        void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
        void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
