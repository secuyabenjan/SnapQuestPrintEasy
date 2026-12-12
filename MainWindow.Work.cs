using SnapQuestPhotoPrint.Core;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SnapQuestPhotoPrint;

/// <summary>One small picture in the row of pages under the preview.</summary>
internal sealed class SheetThumb(int page) : INotifyPropertyChanged
{
    private ImageSource? _image;
    public int Number => page + 1;
    public string Label => $"Page {page + 1}";
    public ImageSource? Image { get => _image; set { _image = value; PropertyChanged?.Invoke(this, new(nameof(Image))); } }
    public event PropertyChangedEventHandler? PropertyChanged;
}

// Quick steps: adding photos, sizes and copies for several photos at once, moving between pages, and shortcuts.
public partial class MainWindow
{
    private const string NoPrinter = "(Choose printer)";
    private static readonly string[] PhotoTypes = [".jpg", ".jpeg", ".png", ".tif", ".tiff", ".webp"];
    private readonly ObservableCollection<SheetThumb> _thumbs = [];
    private int _page, _thumbRun;

    private void Say(string text, bool problem = false) { MessageText.Text = text; MessageText.ToolTip = text; MessageText.Foreground = problem ? Brushes.Firebrick : new SolidColorBrush(Color.FromRgb(40, 100, 68)); }
    private static string Count(int n, string what) => $"{n} {what}{(n == 1 ? "" : "s")}";
    private static bool Same(double a, double b) => Math.Abs(a - b) < .05;

    // ---- Adding and removing photos
    private void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Add every photo in a folder" };
        if (dlg.ShowDialog(this) == true) _ = AddPaths([dlg.FolderName]);
    }
    /// <summary>Reads photos in the background, so the screen stays usable while many are added. Folders add every photo inside.</summary>
    private async Task AddPaths(IEnumerable<string> paths)
    {
        var given = paths.ToList(); Say("Looking for photos…");
        var files = await Task.Run(() => given.SelectMany(p => Directory.Exists(p)
            ? Directory.EnumerateFiles(p, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }).Where(f => PhotoTypes.Contains(Path.GetExtension(f).ToLowerInvariant())).Order(StringComparer.CurrentCultureIgnoreCase)
            : (IEnumerable<string>)[p]).ToList());
        if (files.Count == 0) { Say("No photos were found there.", true); return; }
        var loaded = new ImagePipeline.LoadedPhoto?[files.Count]; var errors = new string?[files.Count]; int done = 0; bool finished = false;
        IProgress<int> progress = new Progress<int>(n => { if (!finished) Say($"Adding photos… {n} of {files.Count}"); });
        await Task.Run(() => Parallel.For(0, files.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount - 1, 1, 6) }, i =>
        {
            try { loaded[i] = File.Exists(files[i]) ? ImagePipeline.Load(files[i]) : throw new FileNotFoundException("The file is missing."); }
            catch (Exception ex) { errors[i] = $"{Path.GetFileName(files[i])}: {ex.Message}"; }
            progress.Report(Interlocked.Increment(ref done));
        }));
        finished = true;
        var add = files.Select((f, i) => (File: f, Photo: loaded[i])).Where(x => x.Photo is not null).Select(x => new PhotoItem
        {
            SourcePath = x.File, PixelWidth = x.Photo!.PixelWidth, PixelHeight = x.Photo.PixelHeight, Thumbnail = x.Photo.Thumbnail,
            FinishedWidthMm = _job.ItemWidthMm, FinishedHeightMm = _job.ItemHeightMm, PresetName = _job.PresetName
        }).ToList();
        if (add.Count > 0) { CaptureUndo(); _job.Items.AddRange(add); RefreshItems(); RenderAll(); }
        var bad = errors.OfType<string>().ToList();
        Say($"Added {Count(add.Count, "photo")}.{(bad.Count > 0 ? $" {bad.Count} could not be added." : "")}", bad.Count > 0);
        if (bad.Count > 0) MessageBox.Show(this, string.Join(Environment.NewLine, bad.Take(15)) + (bad.Count > 15 ? $"\n…and {bad.Count - 15} more" : ""), "Some photos could not be added", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
    private void LoadThumbnails() => Parallel.ForEach(_job.Items.Where(i => i.Thumbnail is null), i =>
    {
        try { if (File.Exists(i.SourcePath)) i.Thumbnail = ImagePipeline.Load(i.SourcePath).Thumbnail; } catch { /* The row and preflight show the problem. */ }
    });
    private void Remove(List<PhotoItem> items)
    {
        if (items.Count == 0) return;
        CaptureUndo(); _job.Items.RemoveAll(items.Contains); RefreshItems(); RenderAll(); Say($"Removed {Count(items.Count, "photo")}. Undo brings {(items.Count == 1 ? "it" : "them")} back.");
    }
    private void Remove_Click(object sender, RoutedEventArgs e) { if ((sender as FrameworkElement)?.Tag is PhotoItem i) Remove([i]); }
    private void RemoveTicked_Click(object sender, RoutedEventArgs e) => Remove(Ticked);
    private void NewJob_Click(object sender, RoutedEventArgs e) => NewJob();
    private void NewJob()
    {
        if (_job.Items.Count > 0) CaptureUndo();
        var next = Copy(_job); next.Id = Guid.NewGuid().ToString("N"); next.Name = "Untitled job"; next.Items = []; next.MatchPhotoShape = true;
        _job = next; _page = 0; _loading = true; ShowSheetSettings(); _loading = false; RefreshItems(); RenderAll(); Say("New job. Paper, size and printer are kept. Undo brings the last job back.");
    }
    private static T Copy<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value))!;

    // ---- Ticked photos. With none ticked, size and copies apply to every photo.
    private List<PhotoItem> Ticked { get { var on = ItemsList.SelectedItems.Cast<PhotoItem>().ToHashSet(); return [.. _job.Items.Where(on.Contains)]; } }
    private List<PhotoItem> Targets => Ticked is { Count: > 0 } some ? some : [.. _job.Items];
    private void Ticked_Changed(object sender, SelectionChangedEventArgs e) { if (!_busy) ShowTargets(); }
    private void TickAll_Click(object sender, RoutedEventArgs e) { if (TickAll.IsChecked == true) ItemsList.SelectAll(); else ItemsList.UnselectAll(); }
    private void ShowTargets()
    {
        int ticked = Ticked.Count; var targets = Targets; bool any = targets.Count > 0, was = _busy; _busy = true;
        TargetText.Text = !any ? "" : ticked > 0 ? $"For {Count(ticked, "ticked photo")}" : targets.Count == 1 ? "" : $"For all {targets.Count} photos";
        RemoveButton.IsEnabled = ticked > 0; TickAll.IsChecked = any && ticked == _job.Items.Count; TickAll.IsEnabled = FillButton.IsEnabled = AllCopiesBox.IsEnabled = any;
        string copies = !any ? "1" : targets.All(i => i.Quantity == targets[0].Quantity) ? targets[0].Quantity.ToString() : "";
        // Leaves an emptied box alone while staff are still typing in it.
        if (!AllCopiesBox.IsKeyboardFocusWithin || int.TryParse(AllCopiesBox.Text, out int typed) && typed.ToString() != copies) AllCopiesBox.Text = copies;
        var (w, h) = any ? (targets[0].FinishedWidthMm, targets[0].FinishedHeightMm) : (_job.ItemWidthMm, _job.ItemHeightMm);
        bool one = targets.All(i => Same(i.FinishedWidthMm, w) && Same(i.FinishedHeightMm, h)) && _job.Template is null;
        foreach (Button b in SizeButtons.Children)
        {
            bool on = one && b.Tag is SizePreset p && Same(p.WidthMm, w) && Same(p.HeightMm, h);
            b.Background = new SolidColorBrush(on ? Color.FromRgb(40, 100, 68) : Color.FromRgb(233, 237, 243)); b.Foreground = on ? Brushes.White : new SolidColorBrush(Color.FromRgb(24, 33, 47));
        }
        _busy = was;
    }

    // ---- Sizes
    private void BuildSizeButtons()
    {
        foreach (var (text, start) in new[] { ("1 × 1", "ID · 1 × 1"), ("2 × 2", "ID · 2 × 2"), ("Passport", "ID · 35 × 45"), ("Wallet", "Wallet"), ("4R", "4R"), ("5R", "5R"), ("Card 90×54", "Calling card · 90"), ("Card 3.5×2", "Calling card · 3.5") })
        {
            var preset = _presets.First(p => p.Name.StartsWith(start)); var b = new Button { Content = text, Tag = preset, ToolTip = preset.Name, Padding = new Thickness(2, 8, 2, 8), Margin = new Thickness(0, 0, 4, 4), FontSize = 12 };
            b.Click += (s, e) => PickSize(preset); SizeButtons.Children.Add(b);
        }
    }
    private void PickSize(SizePreset p)
    {
        CaptureUndo(); SetSize(p.Name, p.WidthMm, p.HeightMm); _store.SetSetting("last-preset", p.Name); _loading = true;
        PresetBox.SelectedItem = p; WidthBox.Text = DisplayDimension(p.WidthMm); HeightBox.Text = DisplayDimension(p.HeightMm); _loading = false; RenderAll();
    }
    /// <summary>Also becomes the size for photos added next.</summary>
    private void SetSize(string name, double w, double h)
    {
        _job.PresetName = name; _job.ItemWidthMm = w; _job.ItemHeightMm = h;
        foreach (var i in Targets) { i.PresetName = name; i.FinishedWidthMm = w; i.FinishedHeightMm = h; i.Refresh(); }
    }

    // ---- Copies
    private void SetCopies(List<PhotoItem> items, Func<PhotoItem, int> copies)
    {
        var change = items.Select(i => (Item: i, Copies: Math.Clamp(copies(i), 0, 10000))).Where(c => c.Item.Quantity != c.Copies || _invalidCounts.Contains(c.Item)).ToList(); if (change.Count == 0) return;
        CaptureUndo(); foreach (var (item, n) in change) { _invalidCounts.Remove(item); item.Quantity = n; item.Refresh(); }
        RenderAll();
    }
    private void Fewer_Click(object sender, RoutedEventArgs e) { if ((sender as Button)?.Tag is PhotoItem i) SetCopies([i], x => x.Quantity - 1); }
    private void More_Click(object sender, RoutedEventArgs e) { if ((sender as Button)?.Tag is PhotoItem i) SetCopies([i], x => x.Quantity + 1); }
    private void AllFewer_Click(object sender, RoutedEventArgs e) => SetCopies(Targets, i => i.Quantity - 1);
    private void AllMore_Click(object sender, RoutedEventArgs e) => SetCopies(Targets, i => i.Quantity + 1);
    private void AllCopies_Changed(object sender, TextChangedEventArgs e) { if (!_loading && !_busy && int.TryParse(AllCopiesBox.Text, out int n) && n is >= 0 and <= 10000) SetCopies(Targets, _ => n); }
    private void FillSheet_Click(object sender, RoutedEventArgs e)
    {
        var targets = Targets; if (_layout.Errors.Count > 0 || targets.Count == 0) { Say("Fix the layout problem first, then fill the sheet.", true); return; }
        var trial = Copy(_job); var ids = targets.Select(i => i.Id).ToHashSet(); var add = trial.Items.Where(i => ids.Contains(i.Id)).ToList();
        int sheets = Math.Max(1, _layout.PageCount), added = 0;
        for (; added < 1000; added++)
        {
            var next = add.MinBy(i => i.Quantity)!; next.Quantity++; var layout = LayoutEngine.Pack(trial);
            if (layout.PageCount > sheets || layout.Errors.Count > 0) { next.Quantity--; break; }
        }
        if (added == 0) { Say("The last sheet is already full."); return; }
        SetCopies(targets, i => add.First(x => x.Id == i.Id).Quantity); Say($"Added {added} {(added == 1 ? "copy" : "copies")} to fill the sheet.");
    }

    // ---- Pages
    private void GoToPage(int page)
    {
        int last = Math.Max(0, _layout.PageCount - 1); _page = Math.Clamp(page, 0, last); DrawPage();
        PageText.Text = $"Page {_page + 1} of {last + 1}"; PrevButton.IsEnabled = _page > 0; NextButton.IsEnabled = _page < last;
        bool was = _loading; _loading = true; SheetStrip.SelectedIndex = _page < _thumbs.Count ? _page : -1; _loading = was; if (SheetStrip.SelectedItem is object now) SheetStrip.ScrollIntoView(now);
    }
    private void PrevPage_Click(object sender, RoutedEventArgs e) => GoToPage(_page - 1);
    private void NextPage_Click(object sender, RoutedEventArgs e) => GoToPage(_page + 1);
    private void SheetStrip_Changed(object sender, SelectionChangedEventArgs e) { if (!_loading && SheetStrip.SelectedIndex >= 0 && SheetStrip.SelectedIndex != _page) GoToPage(SheetStrip.SelectedIndex); }
    private void SheetStrip_Wheel(object sender, MouseWheelEventArgs e) { e.Handled = true; GoToPage(_page + (e.Delta < 0 ? 1 : -1)); }
    /// <summary>Draws the small pages one at a time when the app is idle. A newer change stops an older run.</summary>
    private async void DrawThumbs()
    {
        const int high = 132; int run = ++_thumbRun, pages = _layout.PageCount; var (job, layout) = (_job, _layout); bool was = _loading; _loading = true;
        while (_thumbs.Count > pages) _thumbs.RemoveAt(_thumbs.Count - 1);
        while (_thumbs.Count < pages) _thumbs.Add(new(_thumbs.Count));
        _loading = was; SheetStrip.Visibility = pages > 1 ? Visibility.Visible : Visibility.Collapsed; if (pages < 2 || layout.Errors.Count > 0) return;
        for (int n = 0; n < pages; n++)
        {
            await Dispatcher.Yield(DispatcherPriority.Background); if (run != _thumbRun) return;
            try
            {
                const double u = 96 / 25.4; double scale = high / (job.PaperHeightMm * u); int wide = Math.Clamp((int)(job.PaperWidthMm * u * scale), 1, 2000);
                var page = BuildPrintPage(job, layout, n, p => ImagePipeline.PreviewCrop(p.Item, p.Width, p.Height, p.AutoRotated), null);
                var small = new DrawingVisual(); using (var dc = small.RenderOpen()) { dc.PushTransform(new ScaleTransform(scale, scale)); dc.DrawDrawing(page.Drawing); }
                var image = new RenderTargetBitmap(wide, high, 96, 96, PixelFormats.Pbgra32); image.Render(small); image.Freeze(); _thumbs[n].Image = image;
            }
            catch { /* The large preview reports photos that cannot be read. */ }
        }
    }

    // ---- Keyboard
    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (Shortcut(e.Key, Keyboard.Modifiers == ModifierKeys.Control, Keyboard.FocusedElement is TextBox, Keyboard.FocusedElement is ComboBox or ComboBoxItem)) e.Handled = true;
    }
    private bool Shortcut(Key key, bool ctrl, bool typing, bool list)
    {
        if (!((UIElement)Content).IsEnabled) return false; // The printer is being checked.
        var none = new RoutedEventArgs();
        switch (key)
        {
            case Key.O when ctrl: AddPhotos(); return true;
            case Key.P when ctrl: Print_Click(this, none); return true;
            case Key.S when ctrl: SaveJob_Click(this, none); return true;
            case Key.N when ctrl: NewJob(); return true;
            case Key.Z when ctrl: Undo_Click(this, none); return true;
            case Key.Y when ctrl: Redo_Click(this, none); return true;
            case Key.PageDown when !ctrl && !list: GoToPage(_page + 1); return true;
            case Key.PageUp when !ctrl && !list: GoToPage(_page - 1); return true;
            case Key.Delete when !ctrl && !typing && !list && Ticked.Count > 0: Remove(Ticked); return true;
            default: return false;
        }
    }
}
