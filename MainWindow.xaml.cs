using Microsoft.Win32;
using SnapQuestPhotoPrint.Core;
using System.Printing;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SnapQuestPhotoPrint;

public partial class MainWindow : Window
{
    private readonly LocalStore _store;
    private PrintJob _job = new();
    private LayoutResult _layout = new();
    private bool _busy, _loading = true;
    private readonly Stack<string> _undo = new(), _redo = new();
    private readonly List<SizePreset> _presets = [
        new("4R · 4 × 6 in",101.6,152.4), new("5R · 5 × 7 in",127,177.8),
        new("ID · 1 × 1 in",25.4,25.4), new("ID · 2 × 2 in",50.8,50.8), new("ID · 35 × 45 mm",35,45),
        new("Calling card · 90 × 54 mm",90,54), new("Calling card · 3.5 × 2 in",88.9,50.8), new("Wallet · 2.5 × 3.5 in",63.5,88.9), new("Custom",50.8,50.8)];
    private readonly List<PaperPreset> _papers = [new("A4",210,297),new("US Letter",215.9,279.4),new("4 × 6 in stock",101.6,152.4),new("5 × 7 in stock",127,177.8),new("Custom",210,297)];
    private readonly HashSet<string> _builtInSizes, _builtInPapers;
    private SizePreset CustomSize => _presets.First(p => p.Name == "Custom");
    private PaperPreset CustomPaper => _papers.First(p => p.Name == "Custom");
    public List<SizePreset> AvailablePresets => _presets;
    private string _tempDir = Path.Combine(Path.GetTempPath(), "SnapQuestPhotoPrint", Guid.NewGuid().ToString("N"));

    private static string AppVersion => System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(MainWindow).Assembly)?.InformationalVersion ?? "";
    public MainWindow() : this(new LocalStore()) { }
    internal MainWindow(LocalStore store)
    {
        _store = store;
        InitializeComponent();
        Directory.CreateDirectory(_tempDir); SheetStrip.ItemsSource = _thumbs; BuildSizeButtons();
        _job.MatchPhotoShape = true; _builtInSizes = [.. _presets.Select(p => p.Name)]; _builtInPapers = [.. _papers.Select(p => p.Name)];
        LoadReusableSettings();
        SeedSampleJobs();
        _loading=true;
        PresetBox.ItemsSource = _presets; PresetBox.DisplayMemberPath = "Name";
        PaperBox.ItemsSource = _papers; PaperBox.DisplayMemberPath = "Name";
        PresetBox.SelectedItem=_presets.FirstOrDefault(p=>p.Name==_store.GetSetting("last-preset"))??_presets[3];
        PaperBox.SelectedItem=_papers.FirstOrDefault(p=>p.Name==_store.GetSetting("last-paper"))??_papers[0];
        var stock = (PaperPreset)PaperBox.SelectedItem;
        _job.SetPaper(stock, stock.WidthMm > stock.HeightMm);
        WidthBox.Text = DisplayDimension(((SizePreset)PresetBox.SelectedItem).WidthMm);
        HeightBox.Text = DisplayDimension(((SizePreset)PresetBox.SelectedItem).HeightMm);
        ShowSheetSettings();
        var printers = GetPrinters(); PrinterBox.ItemsSource = printers; PrinterBox.SelectedItem = printers.FirstOrDefault(x => x == _store.GetSetting("last-printer")) ?? printers.FirstOrDefault(x => x == DefaultPrinter()) ?? printers.FirstOrDefault();
        if (PrinterBox.SelectedItem is string printer) _job.PrinterName = printer;
        LoadProfiles(); SyncLayout(); WarmPrinter();
        _loading=false; _job.PresetName=((SizePreset)PresetBox.SelectedItem).Name; _job.ItemWidthMm=((SizePreset)PresetBox.SelectedItem).WidthMm; _job.ItemHeightMm=((SizePreset)PresetBox.SelectedItem).HeightMm;
        Title = $"Snap Quest Photo Print {AppVersion}"; DbStatusText.Text = $"Version {AppVersion} · SQLite · " + Path.GetFileName(_store.DatabasePath);
        RenderAll();
    }

    private static List<string> GetPrinters()
    {
        try { using var ps = new LocalPrintServer(); return ps.GetPrintQueues().Select(q => q.Name).OrderBy(x => x).Prepend(NoPrinter).ToList(); }
        catch { return [NoPrinter]; }
    }
    private static string? DefaultPrinter() { try { return LocalPrintServer.GetDefaultPrintQueue()?.Name; } catch { return null; } }
    // Some drivers take seconds to answer the first time, so ask early.
    private void WarmPrinter() { if (PrinterBox.SelectedItem is string s && s != NoPrinter) _ = PrinterDriver.OptionsFor(s); }
    private void LoadReusableSettings()
    {
        try { var list=JsonSerializer.Deserialize<List<SizePreset>>(_store.GetSetting("size-presets")??""); if(list is not null)_presets.AddRange(list.Where(p=>!_presets.Any(x=>x.Name==p.Name))); } catch { }
        try { var list=JsonSerializer.Deserialize<List<PaperPreset>>(_store.GetSetting("paper-sizes")??""); if(list is not null)_papers.AddRange(list.Where(p=>!_papers.Any(x=>x.Name==p.Name))); } catch { }
    }
    private void SeedSampleJobs()
    {
        if (_store.ListJobs().Count != 0) return;
        var samples=AppContext.BaseDirectory;
        var portrait=Path.Combine(samples,"sample-portrait.jpg"); var landscape=Path.Combine(samples,"sample-landscape.jpg");
        if(!File.Exists(portrait)||!File.Exists(landscape)) return;
        try
        {
            var jobs=new List<PrintJob>
            {
                new(){Name="Sample · ID photos · 2 × 2 in",PresetName="ID · 2 × 2 in",ItemWidthMm=50.8,ItemHeightMm=50.8,PaperName="A4",PaperWidthMm=210,PaperHeightMm=297,Items=[NewSample(portrait,"ID · 2 × 2 in",50.8,50.8,6)]},
                new(){Name="Sample · Calling cards · 90 × 54 mm",PresetName="Calling card · 90 × 54 mm",ItemWidthMm=90,ItemHeightMm=54,PaperName="A4",PaperWidthMm=210,PaperHeightMm=297,Items=[NewSample(landscape,"Calling card · 90 × 54 mm",90,54,8)]},
                new(){Name="Sample · 4R full-size prints",PresetName="4R · 4 × 6 in",ItemWidthMm=101.6,ItemHeightMm=152.4,PaperName="A4",PaperWidthMm=210,PaperHeightMm=297,Items=[NewSample(landscape,"4R · 4 × 6 in",101.6,152.4,2)]},
                new(){Name="Sample · Mixed-size sheet",PresetName="Mixed",ItemWidthMm=50.8,ItemHeightMm=50.8,PaperName="A4",PaperWidthMm=210,PaperHeightMm=297,Items=[NewSample(portrait,"ID · 2 × 2 in",50.8,50.8,4),NewSample(landscape,"Calling card · 90 × 54 mm",90,54,4),NewSample(landscape,"4R · 4 × 6 in",101.6,152.4,1)]}
            };
            foreach(var j in jobs) _store.Save(j);
        }
        catch { /* Samples are optional; a fresh blank job remains usable. */ }
        static PhotoItem NewSample(string path,string preset,double w,double h,int qty)
        {var bmp=ImagePipeline.Decode(path);return new PhotoItem{SourcePath=path,PresetName=preset,FinishedWidthMm=w,FinishedHeightMm=h,Quantity=qty,PixelWidth=bmp.PixelWidth,PixelHeight=bmp.PixelHeight};}
    }
    private void CaptureUndo()
    {
        if (_loading) return;
        _undo.Push(JsonSerializer.Serialize(_job)); if (_undo.Count > 50) { var a = _undo.Reverse().Take(50).Reverse().ToArray(); _undo.Clear(); foreach (var s in a) _undo.Push(s); }
        _redo.Clear();
    }
    private void Restore(string json)
    {
        var loaded = JsonSerializer.Deserialize<PrintJob>(json); if (loaded is null) return;
        _job = loaded; LoadThumbnails();
        _loading = true;
        WidthBox.Text = DisplayDimension(_job.ItemWidthMm); HeightBox.Text = DisplayDimension(_job.ItemHeightMm);
        PresetBox.SelectedItem = _presets.FirstOrDefault(p => p.Name == _job.PresetName) ?? CustomSize;
        PaperBox.SelectedItem = _papers.FirstOrDefault(p => p.Name == _job.PaperName) ?? CustomPaper;
        ShowSheetSettings();
        // A job saved without a printer, or on another PC, keeps the printer already chosen here.
        if (_job.PrinterName != NoPrinter && PrinterBox.Items.Contains(_job.PrinterName)) PrinterBox.SelectedItem = _job.PrinterName; else if (PrinterBox.SelectedItem is string s) _job.PrinterName = s;
        LoadProfiles(); SyncLayout();
        _loading = false; RefreshItems(); RenderAll();
    }
    private void Undo_Click(object sender, RoutedEventArgs e) { if (_undo.Count == 0) return; _redo.Push(JsonSerializer.Serialize(_job)); Restore(_undo.Pop()); }
    private void Redo_Click(object sender, RoutedEventArgs e) { if (_redo.Count == 0) return; _undo.Push(JsonSerializer.Serialize(_job)); Restore(_redo.Pop()); }
    private void RefreshItems() { var ticked = ItemsList.SelectedItems.Cast<PhotoItem>().Select(i => i.Id).ToHashSet(); _invalidCounts.Clear(); _busy=true; ItemsList.ItemsSource = null; ItemsList.ItemsSource = _job.Items; foreach (var i in _job.Items.Where(i => ticked.Contains(i.Id))) ItemsList.SelectedItems.Add(i); EmptyHint.Visibility = _job.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed; _busy=false; }
    private void AddPhotos_Click(object sender, RoutedEventArgs e) => AddPhotos();
    private void DropZone_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) => AddPhotos();
    private void AddPhotos()
    {
        var dlg = new OpenFileDialog { Title = "Add photos", Multiselect = true, Filter = "Photo images|*.jpg;*.jpeg;*.png;*.tif;*.tiff;*.webp|All files|*.*" };
        if (dlg.ShowDialog(this) == true) _ = AddPaths(dlg.FileNames);
    }
    private void DropZone_DragOver(object sender, DragEventArgs e) { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; }
    private void DropZone_Drop(object sender, DragEventArgs e) { if (e.Data.GetData(DataFormats.FileDrop) is string[] files) _ = AddPaths(files); }
    private readonly HashSet<PhotoItem> _invalidCounts = new();
    private void Quantity_Changed(object sender, TextChangedEventArgs e)
    {
        if (_busy || sender is not TextBox box || box.Tag is not PhotoItem item) return;
        if (!int.TryParse(box.Text, out int n) || n is < 0 or > 10000)
        {
            _invalidCounts.Add(item);
            RenderAll();
            return;
        }
        bool corrected = _invalidCounts.Remove(item);
        if (item.Quantity == n) { if (corrected) RenderAll(); return; }
        CaptureUndo(); item.Quantity = n; RenderAll();
    }
    private void Crop_Click(object sender, RoutedEventArgs e) { if ((sender as Button)?.Tag is PhotoItem item) Crop(item); }
    private void Crop(PhotoItem item)
    {
        if (!File.Exists(item.SourcePath)) { Say($"{item.Name} is missing. Use “Find missing file…” first.", true); return; }
        var slot = _job.Template is null ? null : _layout.Placements.FirstOrDefault(p => p.Item == item);
        // Show the frame in the shape that will print, which can be turned to match the photo.
        var view = Copy(item); (view.FinishedWidthMm, view.FinishedHeightMm) = LayoutEngine.Finished(_job, item);
        var win = new CropWindow(view, slot is null ? 0 : slot.AutoRotated ? slot.Height : slot.Width, slot is null ? 0 : slot.AutoRotated ? slot.Width : slot.Height, _store) { Owner = this };
        if (win.ShowDialog() != true) return;
        CaptureUndo(); item.CropX = win.Item.CropX; item.CropY = win.Item.CropY; item.Zoom = win.Item.Zoom; item.Rotation = win.Item.Rotation; item.FitMode = win.Item.FitMode; item.Adjust = win.Item.Adjust; RenderAll();
    }
    private void Relink_Click(object sender,RoutedEventArgs e)
    {
        if((sender as FrameworkElement)?.Tag is not PhotoItem item)return;
        var dlg=new OpenFileDialog{Title="Relink source image",Filter="Photo images|*.jpg;*.jpeg;*.png;*.tif;*.tiff;*.webp|All files|*.*"};
        if(dlg.ShowDialog(this)!=true)return;
        try{var bmp=ImagePipeline.Decode(dlg.FileName);CaptureUndo();item.SourcePath=dlg.FileName;item.PixelWidth=bmp.PixelWidth;item.PixelHeight=bmp.PixelHeight;item.Thumbnail=ImagePipeline.Thumbnail(dlg.FileName);RefreshItems();RenderAll();}
        catch(Exception ex){MessageBox.Show(this,"This file could not be decoded: "+ex.Message,"Relink failed",MessageBoxButton.OK,MessageBoxImage.Error);}
    }
    private void Preset_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || PresetBox.SelectedItem is not SizePreset p) return;
        PickSize(p);
    }
    private void ItemPreset_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || sender is not ComboBox cb || cb.Tag is not PhotoItem item || cb.SelectedItem is not SizePreset p) return;
        // Rows also select their saved size while loading; only a choice made by staff may change it.
        if (!cb.IsDropDownOpen && !cb.IsKeyboardFocusWithin) return;
        if (item.PresetName==p.Name && Math.Abs(item.FinishedWidthMm-p.WidthMm)<.001 && Math.Abs(item.FinishedHeightMm-p.HeightMm)<.001) return;
        CaptureUndo(); item.PresetName=p.Name; item.FinishedWidthMm=p.WidthMm; item.FinishedHeightMm=p.HeightMm; item.Refresh(); RenderAll();
    }
    private bool IsInches => UnitBox.SelectedIndex == 1;
    private string DisplayDimension(double mm) => (IsInches ? mm / 25.4 : mm).ToString("0.###");
    private void Unit_Changed(object sender, SelectionChangedEventArgs e)
    { if (WidthBox is null || _loading) return; _loading = true; WidthBox.Text = DisplayDimension(_job.ItemWidthMm); HeightBox.Text = DisplayDimension(_job.ItemHeightMm); _loading = false; }
    private void Dimension_Changed(object sender, TextChangedEventArgs e)
    {
        if (_loading || WidthBox is null || HeightBox is null || UnitBox is null || !double.TryParse(WidthBox.Text, out var w) || !double.TryParse(HeightBox.Text, out var h) || w <= 0 || h <= 0) return;
        CaptureUndo(); double factor = IsInches ? 25.4 : 1; SetSize("Custom", w * factor, h * factor);
        _loading = true; PresetBox.SelectedItem = CustomSize; _loading = false; RenderAll();
    }
    private void ShowSheetSettings()
    {
        OrientationBox.SelectedIndex = _job.Landscape ? 1 : 0;
        MarginBox.Text = _job.MarginMm.ToString();
        GapBox.Text = _job.GapMm.ToString();
        MarksCheck.IsChecked = _job.CutMarks; RotateCheck.IsChecked = _job.AllowRotation; ShapeCheck.IsChecked = _job.MatchPhotoShape;
        BorderCheck.IsChecked = _job.PrintPhotoBorder; SharedCheck.IsChecked = _job.SharedCutLines; SharedCheck.IsEnabled = _job.CutMarks && _job.Template is null;
    }

    private void Orientation_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _job.Landscape == (OrientationBox.SelectedIndex == 1)) return;
        CaptureUndo();
        (_job.PaperWidthMm, _job.PaperHeightMm) = (_job.PaperHeightMm, _job.PaperWidthMm);
        RenderAll();
    }

    private static bool ReadMm(TextBox box, out double value) =>
        double.TryParse(box.Text, System.Globalization.NumberStyles.Float, null, out value)
        && double.IsFinite(value) && value >= 0;

    private bool ValidSpacing => ReadMm(MarginBox, out _) && ReadMm(GapBox, out _);

    private void Spacing_Changed(object sender, TextChangedEventArgs e)
    {
        if (_loading) return;
        if (ReadMm(MarginBox, out var margin) && ReadMm(GapBox, out var gap))
        {
            CaptureUndo();
            _job.MarginMm = margin;
            _job.GapMm = gap;
        }
        RenderAll();
    }

    private void Paper_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _job.Template is not null || PaperBox.SelectedItem is not PaperPreset p) return;
        CaptureUndo(); _job.SetPaper(p, OrientationBox.SelectedIndex == 1); _store.SetSetting("last-paper",p.Name); RenderAll();
    }
    private void Printer_Changed(object sender, SelectionChangedEventArgs e)
    { if (_loading || PrinterBox.SelectedItem is not string s) return; CaptureUndo(); _job.PrinterName = s; _store.SetSetting("last-printer",s); LoadProfiles(); MatchProfile(); WarmPrinter(); ShowPreflight(); }
    // The sheet, spacing and photo size come from the template while one is in use.
    private void SyncLayout()
    {
        bool was = _loading; _loading = true;
        var list = new List<object> { "Auto arrange" }; list.AddRange(_store.ListTemplates());
        if (_job.Template is not null && !list.Any(t => (t as SheetTemplate)?.Id == _job.Template.Id)) list.Add(_job.Template);
        LayoutBox.ItemsSource = list; LayoutBox.SelectedItem = _job.Template is null ? list[0] : list.First(t => (t as SheetTemplate)?.Id == _job.Template.Id);
        PaperBox.SelectedItem = _papers.FirstOrDefault(p => p.Name == _job.PaperName) ?? CustomPaper;
        ShowSheetSettings();
        foreach (var c in new Control[] { PaperBox, OrientationBox, MarginBox, GapBox, BorderCheck, MarksCheck, RotateCheck, ShapeCheck, PresetBox, WidthBox, HeightBox, UnitBox }) c.IsEnabled = _job.Template is null;
        SizeButtons.IsEnabled = _job.Template is null; _loading = was;
    }
    private void Layout_Changed(object sender, SelectionChangedEventArgs e) { if (!_loading) UseTemplate(LayoutBox.SelectedItem as SheetTemplate); }
    private void UseTemplate(SheetTemplate? t) { CaptureUndo(); _job.UseTemplate(t); SyncLayout(); RenderAll(); }
    private void Templates_Click(object sender, RoutedEventArgs e)
    {
        var w = new TemplatesWindow(_store, _papers, _presets, _job.Template?.Id) { Owner = this }; w.ShowDialog();
        if (w.Chosen is not null) UseTemplate(w.Chosen);
        else if (_job.Template is SheetTemplate now && w.SavedIds.Contains(now.Id) && _store.ListTemplates().FirstOrDefault(t => t.Id == now.Id) is SheetTemplate saved) UseTemplate(saved);
        else SyncLayout();
    }
    private PrinterProfile? Profile => ProfileBox.SelectedItem as PrinterProfile;
    private static string ProfileKey(string printer) => "last-profile:" + printer;
    private void LoadProfiles()
    {
        bool was = _loading; _loading = true;
        string printer = PrinterBox.SelectedItem as string ?? ""; string? last = _store.GetSetting(ProfileKey(printer));
        var list = new List<object> { "(No profile)" }; list.AddRange(_store.ListProfiles().Where(p => p.PrinterName == printer));
        ProfileBox.ItemsSource = list;
        // Until staff make a choice for this printer, use a profile that fits the paper.
        ProfileBox.SelectedItem = list.FirstOrDefault(p => p is PrinterProfile x && x.Id == last) ?? (last is null ? Fitting(list) : null) ?? list[0];
        _loading = was;
    }
    private void Profile_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || PrinterBox.SelectedItem is not string printer) return;
        _store.SetSetting(ProfileKey(printer), Profile?.Id ?? ""); UseProfilePaper();
    }
    private void UseProfilePaper()
    {
        if (Profile is not PrinterProfile p || p.Fits(_job) || _job.Template is not null) { ShowPreflight(); return; }
        CaptureUndo(); _job.SetPaper(new(p.PaperName, p.PaperWidthMm, p.PaperHeightMm), p.PaperWidthMm > p.PaperHeightMm); _store.SetSetting("last-paper", p.PaperName);
        SyncLayout(); RenderAll(); Say($"Paper set to {p.PaperText} from the profile.");
    }
    private PrinterProfile? Fitting(System.Collections.IEnumerable list) => list.OfType<PrinterProfile>().Where(p => p.Fits(_job)).OrderByDescending(p => p.State).FirstOrDefault();
    /// <summary>When the paper changes, moves to this printer's profile for that paper. “(No profile)” stays as chosen.</summary>
    private void MatchProfile()
    {
        if (Profile is not PrinterProfile now || now.Fits(_job) || Fitting(ProfileBox.Items) is not PrinterProfile fit) return;
        bool was = _loading; _loading = true; ProfileBox.SelectedItem = fit; _loading = was; _store.SetSetting(ProfileKey(fit.PrinterName), fit.Id); Say($"Switched to the profile “{fit.Name}” for this paper.");
    }
    private void Profiles_Click(object sender, RoutedEventArgs e)
    {
        var printer = PrinterBox.SelectedItem as string ?? "";
        var w = new ProfilesWindow(_store, _papers, PrinterBox.Items.Cast<string>().Skip(1).ToList(), printer, _job, Profile?.Id) { Owner = this };
        w.ShowDialog();
        // A profile just set up for the current printer is the one staff expect to print with.
        if (w.LastSaved is PrinterProfile p)
        {
            _store.SetSetting(ProfileKey(p.PrinterName), p.Id);
            if (printer == NoPrinter && PrinterBox.Items.Contains(p.PrinterName)) PrinterBox.SelectedItem = p.PrinterName;
        }
        LoadProfiles(); if (w.LastSaved is not null && w.LastSaved.Id == Profile?.Id) UseProfilePaper(); else ShowPreflight();
    }
    private void Setting_Changed(object sender, RoutedEventArgs e)
    { if (_loading || MarksCheck is null || RotateCheck is null || SharedCheck is null || ShapeCheck is null) return; CaptureUndo(); _job.MatchPhotoShape = ShapeCheck.IsChecked == true; _job.PrintPhotoBorder = BorderCheck.IsChecked == true; _job.CutMarks = MarksCheck.IsChecked == true; _job.AllowRotation = RotateCheck.IsChecked == true;
        if (_job.SharedCutLines != (SharedCheck.IsChecked == true))
        {
            // Shared lines are meant for touching photos; corner marks need their usual gap back.
            _job.SharedCutLines = !_job.SharedCutLines; _job.GapMm = _job.SharedCutLines ? 0 : Math.Max(_job.GapMm, 2 * LayoutEngine.MarkReachMm);
            _loading = true; GapBox.Text = _job.GapMm.ToString(); _loading = false;
        }
        SharedCheck.IsEnabled = _job.CutMarks; RenderAll();
    }

    private void RenderAll()
    {
        if (PreviewCanvas is null) return;
        _job.PaperWidthMm = Math.Max(1, _job.PaperWidthMm); _job.PaperHeightMm = Math.Max(1, _job.PaperHeightMm);
        _layout = ValidSpacing ? LayoutEngine.Pack(_job) : new LayoutResult();
        if (!ValidSpacing) _layout.Errors.Add("Enter a non-negative margin and gap in mm.");
        if (_invalidCounts.Count > 0) _layout.Errors.Add("Copies must be a whole number from 0 to 10,000.");
        MatchProfile(); DrawThumbs(); GoToPage(_page);
        var copies = _job.Items.Where(i => i.Quantity > 0).ToList(); bool mixed = copies.Any(i => !Same(i.FinishedWidthMm, copies[0].FinishedWidthMm) || !Same(i.FinishedHeightMm, copies[0].FinishedHeightMm));
        var (sizeW, sizeH) = copies.Count > 0 ? (copies[0].FinishedWidthMm, copies[0].FinishedHeightMm) : (_job.ItemWidthMm, _job.ItemHeightMm);
        SummaryText.Text = $"{_job.PaperName} · {_job.PaperWidthMm:0.#} × {_job.PaperHeightMm:0.#} mm · {(_job.Landscape ? "Landscape" : "Portrait")}";
        SheetCountText.Text = $"{_layout.PageCount} sheet{(_layout.PageCount == 1 ? "" : "s")}";
        FinishedSizeText.Text = _job.Template is not null ? "Set by template" : mixed ? "Mixed sizes" : $"{sizeW:0.##} × {sizeH:0.##} mm";
        PaperSummaryText.Text = $"{_job.PaperName} · {(_job.Template is null ? "Auto arrange" : $"{_job.Template.Name} ({_job.Template.Slots.Count} slots)")} · {(_layout.FullSheet ? "full sheet" : _layout.CutLines.Count > 0 ? "shared cut lines" : _layout.CornerMarks || _layout.Placements.Count == 0 && _job.CutMarks ? "cut marks" : "no marks")}";
        CopiesText.Text = _job.Items.Sum(i => i.Quantity).ToString();
        StatusText.Text = _job.Items.Count == 0 ? "Add photos to begin." : _layout.Errors.Count > 0 ? "Fix this before printing." : $"{Count(_layout.PageCount, "sheet")} ready · {_layout.TotalCopies} photo{(_layout.TotalCopies == 1 ? "" : "s")}";
        PrintButton.Content = _layout.Errors.Count > 0 || _layout.PageCount == 0 ? "Print" : $"Print {Count(_layout.PageCount, "sheet")}";
        ShowTargets(); ShowPreflight();
    }
    private void DrawPage()
    {
        PreviewCanvas.Width = 760; PreviewCanvas.Height = 760 * _job.PaperHeightMm / _job.PaperWidthMm;
        var page = _layout.Placements.Where(p => p.Page == _page).ToList(); PreviewCanvas.Children.Clear();
        double s = PreviewCanvas.Width / _job.PaperWidthMm;
        PreviewCanvas.Children.Add(new System.Windows.Shapes.Rectangle { Width = PreviewCanvas.Width, Height = PreviewCanvas.Height, Fill = Brushes.White, Stroke = new SolidColorBrush(Color.FromRgb(171,181,194)), StrokeThickness = 1 });
        double inset = _job.MarginMm * s;
        if (_job.Template is SheetTemplate template) foreach (var slot in template.Slots.Where(x => x.Width > 0 && x.Height > 0))
        {
            var outline = new System.Windows.Shapes.Rectangle { Width = slot.Width * s, Height = slot.Height * s, Stroke = new SolidColorBrush(Color.FromRgb(108,155,127)), StrokeThickness = 1, StrokeDashArray = [3,3], IsHitTestVisible = false };
            Canvas.SetLeft(outline, slot.X * s); Canvas.SetTop(outline, slot.Y * s); PreviewCanvas.Children.Add(outline);
        }
        else if (!_layout.FullSheet && 2 * inset < Math.Min(PreviewCanvas.Width, PreviewCanvas.Height))
        {
            var guide = new System.Windows.Shapes.Rectangle
            {
                Width = PreviewCanvas.Width - 2 * inset, Height = PreviewCanvas.Height - 2 * inset,
                Stroke = new SolidColorBrush(Color.FromRgb(108,155,127)), StrokeThickness = 1,
                StrokeDashArray = [3,3], IsHitTestVisible = false
            };
            Canvas.SetLeft(guide, inset);
            Canvas.SetTop(guide, inset);
            PreviewCanvas.Children.Add(guide);
        }
        foreach (var p in page)
        {
            try
            {
                var bmp = ImagePipeline.PreviewCrop(p.Item, p.Width, p.Height, p.AutoRotated);
                var img = new Image { Source = bmp, Width = p.Width * s, Height = p.Height * s, Stretch = Stretch.Fill, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = $"{p.Item.Name}\nDouble-click to crop" };
                img.MouseLeftButtonDown += (o, e) => { if (e.ClickCount == 2) Crop(p.Item); else ItemsList.ScrollIntoView(p.Item); };
                Canvas.SetLeft(img, p.X * s); Canvas.SetTop(img, p.Y * s); PreviewCanvas.Children.Add(img);
                if (_job.PrintPhotoBorder)
                {
                    var outline = new System.Windows.Shapes.Rectangle { Width = p.Width * s, Height = p.Height * s, Stroke = Brushes.Black, StrokeThickness = LayoutEngine.BorderMm * s, IsHitTestVisible = false };
                    Canvas.SetLeft(outline, p.X * s); Canvas.SetTop(outline, p.Y * s); PreviewCanvas.Children.Add(outline);
                }
                if (_layout.CornerMarks) DrawPreviewMarks(p, s);
            }
            catch (Exception ex) { var problem = $"Cannot preview {p.Item.Name}: {ex.Message}"; if (!_layout.Errors.Contains(problem)) _layout.Errors.Add(problem); }
        }
        foreach (var l in _layout.CutLines.Where(l => l.Page == _page)) AddPreviewLine(l.X1, l.Y1, l.X2, l.Y2, s);
    }
    private void ShowPreflight()
    {
        var profile = PrinterProfile.Check(Profile, PrinterBox.SelectedItem as string ?? "", _job);
        SettingsText.Text = Profile?.SettingsText ?? ""; SettingsText.Visibility = Profile is null ? Visibility.Collapsed : Visibility.Visible;
        PrinterInfoText.Text = profile.Text + (profile.UseCorrections ? "\n" + Profile!.CorrectionText : "");
        PdfCorrectionCheck.IsEnabled = profile.UseCorrections; if (!profile.UseCorrections) PdfCorrectionCheck.IsChecked = false;
        var warnings = OutputWarnings(Profile);
        WarningsText.Text = _layout.Errors.Count > 0 ? "• " + string.Join("\n• ", _layout.Errors.Take(4)) : _job.Items.Count == 0 ? "" : warnings.Count > 0 ? "Check before printing\n• " + string.Join("\n• ", warnings.Take(4)) + (warnings.Count > 4 ? $"\n• and {warnings.Count - 4} more" : "") : "✓ Everything fits the paper";
    }
    private List<string> OutputWarnings(PrinterProfile? profile)
    {
        var list = _layout.Warnings.ToList();
        if (_layout.FullSheet && profile?.Borderless != true) list.Insert(0, "The photo covers the whole sheet. Use a printer profile with Borderless on, or the edges may stay white.");
        return list;
    }
    private void DrawPreviewMarks(Placement p, double s)
    {
        double g = LayoutEngine.MarkGapMm, l = LayoutEngine.MarkLengthMm;
        foreach (var xx in new[] { p.X, p.X + p.Width }) foreach (var yy in new[] { p.Y, p.Y + p.Height })
        {
            double sx = xx == p.X ? -1 : 1, sy = yy == p.Y ? -1 : 1;
            AddPreviewLine(xx + sx*g, yy, xx + sx*(g+l), yy, s); AddPreviewLine(xx, yy + sy*g, xx, yy + sy*(g+l), s);
        }
    }
    private void AddPreviewLine(double x1, double y1, double x2, double y2, double s)
    {
        var shape = new System.Windows.Shapes.Line { X1=x1*s, Y1=y1*s, X2=x2*s, Y2=y2*s, Stroke=Brushes.Black, StrokeThickness=.55, IsHitTestVisible=false }; PreviewCanvas.Children.Add(shape);
    }

    private void SaveJob_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidSpacing || _invalidCounts.Count > 0) { MessageBox.Show(this, "Correct the copy count, margin and gap before saving."); return; }
        var name = AskText("Save job", "Job name:", _job.Name); if (name is null) return;
        _job.Name = name; _store.Save(_job); Say($"Job “{name}” saved. Use Open job to print it again.");
    }
    private void OpenJob_Click(object sender, RoutedEventArgs e)
    {
        var jobs = _store.ListJobs(); if (jobs.Count == 0) { MessageBox.Show(this, "No saved jobs yet."); return; }
        var pick = new ChoiceWindow("Open or duplicate a saved job", jobs.Select(j => $"{j.Name} · {j.Updated}").ToList()) { Owner=this };
        if (pick.ShowDialog() != true || pick.SelectedIndex < 0) return;
        var data = _store.Load(jobs[pick.SelectedIndex].Id); if (data is null) return;
        CaptureUndo(); if (pick.Duplicate) { data.Id = Guid.NewGuid().ToString("N"); data.Name += " (copy)"; }
        _page = 0; Restore(JsonSerializer.Serialize(data)); Say($"Opened “{_job.Name}”.");
    }
    private void Export_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidateOutput()) return;
        var dlg = new SaveFileDialog { Filter = "PDF document|*.pdf", FileName = (_job.Name == "Untitled job" ? "Photo print job" : _job.Name) + ".pdf" };
        if (dlg.ShowDialog(this) != true) return;
        bool corrected = PdfCorrectionCheck.IsChecked == true;
        try { PdfExporter.Write(_job, _layout, dlg.FileName, _tempDir, corrected ? Profile?.Correction : null); Say($"PDF saved{(corrected ? $" with corrections for “{Profile?.Name}” only" : "")}. Print it at Actual size / 100% on {_job.PaperName}."); }
        catch (Exception ex) { MessageBox.Show(this, "PDF export failed: " + ex.Message, "Export failed", MessageBoxButton.OK, MessageBoxImage.Error); }
    }
    private bool ValidateOutput(bool askAboutWarnings = true)
    {
        if (_layout.Errors.Count > 0) { MessageBox.Show(this, string.Join(Environment.NewLine, _layout.Errors), "Output blocked", MessageBoxButton.OK, MessageBoxImage.Error); return false; }
        if (_job.Items.Count == 0) { MessageBox.Show(this, "Add at least one photo first."); return false; }
        if (_layout.TotalCopies == 0) { MessageBox.Show(this, "Set at least one copy."); return false; }
        var missing = _job.Items.Where(i => !File.Exists(i.SourcePath)).Select(i => i.Name).ToList();
        if (missing.Count > 0) { MessageBox.Show(this, "Relink or remove missing source images before output:\n" + string.Join("\n", missing), "Missing source", MessageBoxButton.OK, MessageBoxImage.Error); return false; }
        if (askAboutWarnings && _layout.Warnings.Count > 0 && MessageBox.Show(this, string.Join(Environment.NewLine, _layout.Warnings.Take(12)) + "\n\nContinue with the selected dimensions?", "Quality review", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return false;
        return true;
    }
    private bool _printing;
    private async void Print_Click(object sender, RoutedEventArgs e)
    {
        if (_printing || !ValidateOutput(false)) return;
        if (PrinterBox.SelectedItem is not string printer || printer == NoPrinter) { Say("Choose a printer first.", true); PrinterBox.Focus(); PrinterBox.IsDropDownOpen = true; return; }
        _printing = true; bool sending = false; var root = (UIElement)Content;
        try
        {
            Say("Checking the printer settings…"); root.IsEnabled = false; PreparedPrint prepared;
            try { prepared = await PrintService.Prepare(printer, Profile?.Settings, _job.PaperWidthMm, _job.PaperHeightMm); } finally { root.IsEnabled = true; }
            var ask = new PrintWindow(_job, _layout.PageCount, _page, prepared, Profile, OutputWarnings(Profile)) { Owner = this };
            if (ask.ShowDialog() != true) { Say("Nothing was printed."); return; }
            sending = true; Say($"Sending {Count(ask.Sheets.Count, "sheet")} to {ask.Prepared.Printer}…"); var status = PrinterProfile.Check(Profile, ask.Prepared.Printer, _job);
            int sent = await PrintService.Print(ask.Prepared, _job, ask.Sheets, Path.Combine(_tempDir, "print"), status.UseCorrections ? Profile!.Correction : null);
            Say($"Sent {Count(sent, "sheet")} to {ask.Prepared.Printer}. Measure the first sheet before a big batch.");
        }
        catch (Exception ex)
        {
            Say(sending ? "Check the printer queue before printing again." : "Nothing was printed. The printer could not be checked.", true);
            MessageBox.Show(this, sending ? "The print may not have been sent completely:\n" + ex.Message + "\n\nCheck the printer queue and paper before printing again. The app did not try again by itself." : "The printer could not be checked, so nothing was printed:\n" + ex.Message, "Printing problem", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { _printing = false; }
    }
    internal static List<DrawingVisual> BuildPrintPages(PrintJob job, LayoutResult layout, string temp, PrintCorrection? correction = null)
    {
        var crops = new CropCache(temp); return [.. Enumerable.Range(0, layout.PageCount).Select(n => BuildPrintPage(job, layout, n, crops.Get, correction))];
    }
    internal static DrawingVisual BuildPrintPage(PrintJob job, LayoutResult layout, int n, Func<Placement, ImageSource> image, PrintCorrection? correction)
    {
        double u=96/25.4, pw=job.PaperWidthMm*u, ph=job.PaperHeightMm*u;
        var v=new DrawingVisual();
        using var dc=v.RenderOpen();
        dc.DrawRectangle(Brushes.White,null,new Rect(0,0,pw,ph));
        bool corrected = PushCorrection(dc, correction);
        foreach(var p in layout.Placements.Where(x=>x.Page==n))
        {
            var r=new Rect(p.X*u,p.Y*u,p.Width*u,p.Height*u); dc.DrawImage(image(p),r);
            if (job.PrintPhotoBorder)
            {
                double stroke = LayoutEngine.BorderMm * u;
                r.Inflate(-stroke / 2, -stroke / 2);
                dc.DrawRectangle(null, new Pen(Brushes.Black, stroke), r);
            }
            if(layout.CornerMarks) DrawMarkGeometry(dc,p,u,ph);
        }
        foreach (var l in layout.CutLines.Where(l => l.Page == n)) dc.DrawLine(new Pen(Brushes.Black, .5), new Point(l.X1 * u, l.Y1 * u), new Point(l.X2 * u, l.Y2 * u));
        if (corrected) dc.Pop();
        return v;
    }
    private static bool PushCorrection(DrawingContext dc, PrintCorrection? k)
    {
        if (k is null || k.IsNone) return false;
        const double u = 96 / 25.4;
        dc.PushTransform(new MatrixTransform(k.ScaleX, 0, 0, k.ScaleY, k.OffsetXMm * u, k.OffsetYMm * u)); return true;
    }
    internal static DrawingVisual BuildCalibrationPage(double paperWidthMm, double paperHeightMm, PrintCorrection? correction)
    {
        const double u = 96 / 25.4; var v = new DrawingVisual(); var proof = new CalibrationProof(paperWidthMm, paperHeightMm);
        using var dc = v.RenderOpen();
        dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, paperWidthMm * u, paperHeightMm * u));
        bool corrected = PushCorrection(dc, correction); var pen = new Pen(Brushes.Black, .8);
        foreach (var l in proof.Lines) dc.DrawLine(pen, new Point(l.X1 * u, l.Y1 * u), new Point(l.X2 * u, l.Y2 * u));
        foreach (var t in proof.Labels(correction))
        {
            var text = new FormattedText(t.Text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Arial"), CalibrationProof.TextMm * u, Brushes.Black, 1);
            dc.DrawText(text, new Point(t.X * u, t.Y * u - text.Baseline));
        }
        if (corrected) dc.Pop();
        return v;
    }
    private static void DrawMarkGeometry(DrawingContext dc, Placement p, double u, double pageH)
    {
        double x=p.X*u,y=p.Y*u,w=p.Width*u,h=p.Height*u,g=LayoutEngine.MarkGapMm*u,l=LayoutEngine.MarkLengthMm*u;
        var pen=new Pen(Brushes.Black,.5); foreach(var xx in new[]{x,x+w}) foreach(var yy in new[]{y,y+h})
        { double sx=xx==x?-1:1,sy=yy==y?-1:1; dc.DrawLine(pen,new Point(xx+sx*g,yy),new Point(xx+sx*(g+l),yy)); dc.DrawLine(pen,new Point(xx,yy+sy*g),new Point(xx,yy+sy*(g+l))); }
    }
    private void Advanced_Click(object sender, RoutedEventArgs e)
    {
        var w=new AdvancedWindow(_presets,_papers) { Owner=this };
        if(w.ShowDialog()==true)
        {
            if(w.Preset is SizePreset p) { _presets.Add(p); _store.SetSetting("size-presets",JsonSerializer.Serialize(_presets.Where(x=>!_builtInSizes.Contains(x.Name)))); PresetBox.ItemsSource=null; PresetBox.ItemsSource=_presets; PresetBox.DisplayMemberPath="Name"; PresetBox.SelectedItem=p; }
            if(w.Paper is PaperPreset q)
            {
                if (_papers.Any(p => p.Name.Equals(q.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    MessageBox.Show(this, "That paper name already exists. Use a unique name.");
                    return;
                }
                _papers.Add(q); _store.SetSetting("paper-sizes",JsonSerializer.Serialize(_papers.Where(x=>!_builtInPapers.Contains(x.Name)))); PaperBox.ItemsSource=null; PaperBox.ItemsSource=_papers; PaperBox.DisplayMemberPath="Name"; PaperBox.SelectedItem=q; SyncLayout(); }
        }
    }
    private static string? AskText(string title,string label,string initial)
    { var w=new TextPromptWindow(title,label,initial); return w.ShowDialog()==true?w.Value:null; }
    protected override void OnClosed(EventArgs e) { _store.Dispose(); base.OnClosed(e); }
}
