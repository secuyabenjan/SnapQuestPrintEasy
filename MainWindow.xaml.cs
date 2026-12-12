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
    private readonly LocalStore _store = new();
    private PrintJob _job = new();
    private LayoutResult _layout = new();
    private bool _busy, _loading = true;
    private readonly Stack<string> _undo = new(), _redo = new();
    private readonly List<SizePreset> _presets = [
        new("4R · 4 × 6 in",101.6,152.4), new("5R · 5 × 7 in",127,177.8),
        new("ID · 1 × 1 in",25.4,25.4), new("ID · 2 × 2 in",50.8,50.8), new("ID · 35 × 45 mm",35,45),
        new("Calling card · 90 × 54 mm",90,54), new("Calling card · 3.5 × 2 in",88.9,50.8), new("Custom",50.8,50.8)];
    private readonly List<PaperPreset> _papers = [new("A4",210,297),new("US Letter",215.9,279.4),new("4 × 6 in stock",101.6,152.4),new("5 × 7 in stock",127,177.8),new("Custom",210,297)];
    public List<SizePreset> AvailablePresets => _presets;
    private string _tempDir = Path.Combine(Path.GetTempPath(), "SnapQuestPhotoPrint", Guid.NewGuid().ToString("N"));

    public MainWindow()
    {
        InitializeComponent();
        Directory.CreateDirectory(_tempDir);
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
        var printers = GetPrinters(); PrinterBox.ItemsSource = printers; PrinterBox.SelectedItem = printers.FirstOrDefault(x => x == _store.GetSetting("last-printer")) ?? printers.FirstOrDefault(x => x == _job.PrinterName) ?? printers.FirstOrDefault();
        if (PrinterBox.SelectedItem is string printer) _job.PrinterName = printer;
        _loading=false; _job.PresetName=((SizePreset)PresetBox.SelectedItem).Name; _job.ItemWidthMm=((SizePreset)PresetBox.SelectedItem).WidthMm; _job.ItemHeightMm=((SizePreset)PresetBox.SelectedItem).HeightMm;
        DbStatusText.Text = "SQLite · " + Path.GetFileName(_store.DatabasePath);
        RenderAll();
    }

    private static List<string> GetPrinters()
    {
        try { using var ps = new LocalPrintServer(); return ps.GetPrintQueues().Select(q => q.Name).OrderBy(x => x).Prepend("(Choose printer)").ToList(); }
        catch { return ["(Choose printer)"]; }
    }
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
        _job = loaded; foreach (var i in _job.Items) { if (File.Exists(i.SourcePath)) try { i.Thumbnail = ImagePipeline.Thumbnail(i.SourcePath); } catch { } }
        _loading = true;
        WidthBox.Text = DisplayDimension(_job.ItemWidthMm); HeightBox.Text = DisplayDimension(_job.ItemHeightMm);
        PresetBox.SelectedItem = _presets.FirstOrDefault(p => p.Name == _job.PresetName) ?? _presets[^1];
        PaperBox.SelectedItem = _papers.FirstOrDefault(p => p.Name == _job.PaperName) ?? _papers[^1];
        ShowSheetSettings();
        MarksCheck.IsChecked = _job.CutMarks; RotateCheck.IsChecked = _job.AllowRotation;
        PrinterBox.SelectedItem = _job.PrinterName;
        _loading = false; RefreshItems(); RenderAll();
    }
    private void Undo_Click(object sender, RoutedEventArgs e) { if (_undo.Count == 0) return; _redo.Push(JsonSerializer.Serialize(_job)); Restore(_undo.Pop()); }
    private void Redo_Click(object sender, RoutedEventArgs e) { if (_redo.Count == 0) return; _undo.Push(JsonSerializer.Serialize(_job)); Restore(_redo.Pop()); }
    private void RefreshItems() { _invalidCounts.Clear(); _busy=true; ItemsList.ItemsSource = null; ItemsList.ItemsSource = _job.Items; EmptyHint.Visibility = _job.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed; _busy=false; }
    private void AddPhotos_Click(object sender, RoutedEventArgs e) => AddPhotos();
    private void DropZone_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) => AddPhotos();
    private void AddPhotos()
    {
        var dlg = new OpenFileDialog { Title = "Add photos", Multiselect = true, Filter = "Photo images|*.jpg;*.jpeg;*.png;*.tif;*.tiff;*.webp|All files|*.*" };
        if (dlg.ShowDialog(this) == true) AddPaths(dlg.FileNames);
    }
    private void DropZone_DragOver(object sender, DragEventArgs e) => e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
    private void DropZone_Drop(object sender, DragEventArgs e) { if (e.Data.GetData(DataFormats.FileDrop) is string[] files) AddPaths(files); }
    private void AddPaths(IEnumerable<string> paths)
    {
        var errors = new List<string>(); var add = new List<PhotoItem>();
        foreach (var path in paths)
        {
            if (!File.Exists(path)) { errors.Add($"Missing: {Path.GetFileName(path)}"); continue; }
            try { var im = ImagePipeline.Decode(path); add.Add(new PhotoItem { SourcePath = path, PixelWidth = im.PixelWidth, PixelHeight = im.PixelHeight, FinishedWidthMm=_job.ItemWidthMm, FinishedHeightMm=_job.ItemHeightMm, PresetName=_job.PresetName, Thumbnail = ImagePipeline.Thumbnail(path) }); }
            catch (Exception ex) { errors.Add($"{Path.GetFileName(path)}: {ex.Message}"); }
        }
        if (add.Count > 0) { CaptureUndo(); _job.Items.AddRange(add); RefreshItems(); RenderAll(); }
        if (errors.Count > 0) MessageBox.Show(this, string.Join(Environment.NewLine, errors), "Some photos could not be imported", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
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
    private void Crop_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not PhotoItem item) return;
        CaptureUndo(); var win = new CropWindow(item) { Owner = this };
        if (win.ShowDialog() == true) { item.CropX = win.Item.CropX; item.CropY = win.Item.CropY; item.Zoom = win.Item.Zoom; item.Rotation = win.Item.Rotation; RenderAll(); }
        else if (_undo.Count > 0) _undo.Pop();
    }
    private void Relink_Click(object sender,RoutedEventArgs e)
    {
        if((sender as Button)?.Tag is not PhotoItem item)return;
        var dlg=new OpenFileDialog{Title="Relink source image",Filter="Photo images|*.jpg;*.jpeg;*.png;*.tif;*.tiff;*.webp|All files|*.*"};
        if(dlg.ShowDialog(this)!=true)return;
        try{var bmp=ImagePipeline.Decode(dlg.FileName);CaptureUndo();item.SourcePath=dlg.FileName;item.PixelWidth=bmp.PixelWidth;item.PixelHeight=bmp.PixelHeight;item.Thumbnail=ImagePipeline.Thumbnail(dlg.FileName);RefreshItems();RenderAll();}
        catch(Exception ex){MessageBox.Show(this,"This file could not be decoded: "+ex.Message,"Relink failed",MessageBoxButton.OK,MessageBoxImage.Error);}
    }
    private void Preset_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || PresetBox.SelectedItem is not SizePreset p) return;
        CaptureUndo(); _job.PresetName = p.Name; _job.ItemWidthMm = p.WidthMm; _job.ItemHeightMm = p.HeightMm;
        _store.SetSetting("last-preset",p.Name);
        foreach (var i in _job.Items) { i.PresetName=p.Name; i.FinishedWidthMm=p.WidthMm; i.FinishedHeightMm=p.HeightMm; }
        _loading = true;
        WidthBox.Text = DisplayDimension(p.WidthMm); HeightBox.Text = DisplayDimension(p.HeightMm);
        _loading = false;
        RenderAll();
    }
    private void ItemPreset_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || sender is not ComboBox cb || cb.Tag is not PhotoItem item || cb.SelectedItem is not SizePreset p) return;
        if (item.PresetName==p.Name && Math.Abs(item.FinishedWidthMm-p.WidthMm)<.001 && Math.Abs(item.FinishedHeightMm-p.HeightMm)<.001) return;
        CaptureUndo(); item.PresetName=p.Name; item.FinishedWidthMm=p.WidthMm; item.FinishedHeightMm=p.HeightMm; RenderAll();
    }
    private bool IsInches => UnitBox.SelectedIndex == 1;
    private string DisplayDimension(double mm) => (IsInches ? mm / 25.4 : mm).ToString("0.###");
    private void Unit_Changed(object sender, SelectionChangedEventArgs e)
    { if (WidthBox is null || _loading) return; _loading = true; WidthBox.Text = DisplayDimension(_job.ItemWidthMm); HeightBox.Text = DisplayDimension(_job.ItemHeightMm); _loading = false; }
    private void Dimension_Changed(object sender, TextChangedEventArgs e)
    {
        if (_loading || WidthBox is null || HeightBox is null || UnitBox is null || !double.TryParse(WidthBox.Text, out var w) || !double.TryParse(HeightBox.Text, out var h) || w <= 0 || h <= 0) return;
        CaptureUndo(); double factor = IsInches ? 25.4 : 1; _job.ItemWidthMm = w * factor; _job.ItemHeightMm = h * factor; _job.PresetName = "Custom";
        foreach (var i in _job.Items) { i.PresetName="Custom"; i.FinishedWidthMm=_job.ItemWidthMm; i.FinishedHeightMm=_job.ItemHeightMm; }
        RenderAll();
    }
    private void ShowSheetSettings()
    {
        OrientationBox.SelectedIndex = _job.Landscape ? 1 : 0;
        MarginBox.Text = _job.MarginMm.ToString();
        GapBox.Text = _job.GapMm.ToString();
        BorderCheck.IsChecked = _job.PrintPhotoBorder;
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
        if (_loading || PaperBox.SelectedItem is not PaperPreset p) return;
        CaptureUndo(); _job.SetPaper(p, OrientationBox.SelectedIndex == 1); _store.SetSetting("last-paper",p.Name); RenderAll();
    }
    private void Printer_Changed(object sender, SelectionChangedEventArgs e)
    { if (_loading || PrinterBox.SelectedItem is not string s) return; CaptureUndo(); _job.PrinterName = s; _store.SetSetting("last-printer",s); PrinterInfoText.Text = "Driver scaling and borderless expansion remain driver-controlled. Profile is unverified."; }
    private void Setting_Changed(object sender, RoutedEventArgs e)
    { if (_loading || MarksCheck is null || RotateCheck is null) return; CaptureUndo(); _job.PrintPhotoBorder = BorderCheck.IsChecked == true; _job.CutMarks = MarksCheck.IsChecked == true; _job.AllowRotation = RotateCheck.IsChecked == true; RenderAll(); }

    private void RenderAll()
    {
        if (PreviewCanvas is null) return;
        _job.PaperWidthMm = Math.Max(1, _job.PaperWidthMm); _job.PaperHeightMm = Math.Max(1, _job.PaperHeightMm);
        PreviewCanvas.Width = 760; PreviewCanvas.Height = 760 * _job.PaperHeightMm / _job.PaperWidthMm;
        _layout = ValidSpacing ? LayoutEngine.Pack(_job) : new LayoutResult();
        if (!ValidSpacing) _layout.Errors.Add("Enter a non-negative margin and gap in mm.");
        if (_invalidCounts.Count > 0) _layout.Errors.Add("Copies must be a whole number from 0 to 10,000.");
        var page = _layout.Placements.Where(p => p.Page == 0).ToList(); PreviewCanvas.Children.Clear();
        double s = PreviewCanvas.Width / _job.PaperWidthMm;
        PreviewCanvas.Children.Add(new System.Windows.Shapes.Rectangle { Width = PreviewCanvas.Width, Height = PreviewCanvas.Height, Fill = Brushes.White, Stroke = new SolidColorBrush(Color.FromRgb(171,181,194)), StrokeThickness = 1 });
        double inset = _job.MarginMm * s;
        if (2 * inset < Math.Min(PreviewCanvas.Width, PreviewCanvas.Height))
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
                var crop = ImagePipeline.RenderCropJpeg(p.Item, p.Width, p.Height, _tempDir,p.AutoRotated);
                var bmp = new BitmapImage(); bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.UriSource = new Uri(crop); bmp.EndInit(); bmp.Freeze();
                var img = new Image { Source = bmp, Width = p.Width * s, Height = p.Height * s, Stretch = Stretch.Fill };
                Canvas.SetLeft(img, p.X * s); Canvas.SetTop(img, p.Y * s); PreviewCanvas.Children.Add(img);
                if (_job.PrintPhotoBorder)
                {
                    var outline = new System.Windows.Shapes.Rectangle { Width = p.Width * s, Height = p.Height * s, Stroke = Brushes.Black, StrokeThickness = LayoutEngine.BorderMm * s, IsHitTestVisible = false };
                    Canvas.SetLeft(outline, p.X * s); Canvas.SetTop(outline, p.Y * s); PreviewCanvas.Children.Add(outline);
                }
                if (_job.CutMarks) DrawPreviewMarks(p, s);
            }
            catch (Exception ex) { _layout.Errors.Add($"Cannot preview {p.Item.Name}: {ex.Message}"); }
        }
        SummaryText.Text = $"{_job.PaperName} · {_job.PaperWidthMm:0.#} × {_job.PaperHeightMm:0.#} mm · {(_job.Landscape ? "Landscape" : "Portrait")}";
        SheetCountText.Text = $"{_layout.PageCount} sheet{(_layout.PageCount == 1 ? "" : "s")}";
        FinishedSizeText.Text = $"{_job.ItemWidthMm:0.##} × {_job.ItemHeightMm:0.##} mm";
        PaperSummaryText.Text = $"{_job.PaperName} · Auto pack · {_job.CutMarks switch { true => "cut marks", false => "no marks" }}";
        CopiesText.Text = _job.Items.Sum(i => i.Quantity).ToString();
        StatusText.Text = _job.Items.Count == 0 ? "Add images to calculate the sheet." : _layout.Errors.Count > 0 ? "Geometry needs adjustment before output." : $"{_layout.TotalCopies} copies · {_layout.PageCount} sheet(s). Verify paper in the print dialog.";
        WarningsText.Text = _layout.Errors.Count > 0 ? "BLOCKED\n• " + string.Join("\n• ", _layout.Errors.Take(4)) : _layout.Warnings.Count > 0 ? "Review before output\n• " + string.Join("\n• ", _layout.Warnings.Take(4)) : _job.Items.Count == 0 ? "No items to check." : "✓ All copies placed\n✓ Layout fits selected margins\n! Driver scale needs verification";
    }
    private void DrawPreviewMarks(Placement p, double s)
    {
        double g = LayoutEngine.MarkGapMm, l = LayoutEngine.MarkLengthMm;
        foreach (var xx in new[] { p.X, p.X + p.Width }) foreach (var yy in new[] { p.Y, p.Y + p.Height })
        {
            double sx = xx == p.X ? -1 : 1, sy = yy == p.Y ? -1 : 1;
            AddLine(xx + sx*g, yy, xx + sx*(g+l), yy); AddLine(xx, yy + sy*g, xx, yy + sy*(g+l));
        }
        void AddLine(double x1, double y1, double x2, double y2)
        {
            var shape = new System.Windows.Shapes.Line { X1=x1*s, Y1=y1*s, X2=x2*s, Y2=y2*s, Stroke=Brushes.Black, StrokeThickness=.55, IsHitTestVisible=false }; PreviewCanvas.Children.Add(shape);
        }
    }

    private void SaveJob_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidSpacing || _invalidCounts.Count > 0) { MessageBox.Show(this, "Correct the copy count, margin and gap before saving."); return; }
        var name = AskText("Save job", "Job name:", _job.Name); if (name is null) return;
        _job.Name = name; _store.Save(_job); MessageBox.Show(this, "Job saved locally and can be reopened or duplicated.", "Saved", MessageBoxButton.OK, MessageBoxImage.Information);
    }
    private void OpenJob_Click(object sender, RoutedEventArgs e)
    {
        var jobs = _store.ListJobs(); if (jobs.Count == 0) { MessageBox.Show(this, "No saved jobs yet."); return; }
        var pick = new ChoiceWindow("Open or duplicate a saved job", jobs.Select(j => $"{j.Name} · {j.Updated}").ToList()) { Owner=this };
        if (pick.ShowDialog() != true || pick.SelectedIndex < 0) return;
        var data = _store.Load(jobs[pick.SelectedIndex].Id); if (data is null) return;
        CaptureUndo(); if (pick.Duplicate) { data.Id = Guid.NewGuid().ToString("N"); data.Name += " (copy)"; }
        Restore(JsonSerializer.Serialize(data));
    }
    private void Export_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidateOutput()) return;
        var dlg = new SaveFileDialog { Filter = "PDF document|*.pdf", FileName = (_job.Name == "Untitled job" ? "Photo print job" : _job.Name) + ".pdf" };
        if (dlg.ShowDialog(this) != true) return;
        try { PdfExporter.Write(_job, _layout, dlg.FileName, _tempDir); MessageBox.Show(this, $"Actual-size PDF exported. Print at Actual size / 100% and select {_job.PaperName} ({_job.PaperWidthMm:0.#} × {_job.PaperHeightMm:0.#} mm).\n\nCheck the PDF page size in your viewer before printing.", "PDF ready", MessageBoxButton.OK, MessageBoxImage.Information); }
        catch (Exception ex) { MessageBox.Show(this, "PDF export failed: " + ex.Message, "Export failed", MessageBoxButton.OK, MessageBoxImage.Error); }
    }
    private bool ValidateOutput()
    {
        if (_layout.Errors.Count > 0) { MessageBox.Show(this, string.Join(Environment.NewLine, _layout.Errors), "Output blocked", MessageBoxButton.OK, MessageBoxImage.Error); return false; }
        if (_job.Items.Count == 0) { MessageBox.Show(this, "Add at least one photo first."); return false; }
        if (_layout.TotalCopies == 0) { MessageBox.Show(this, "Set at least one copy."); return false; }
        var missing = _job.Items.Where(i => !File.Exists(i.SourcePath)).Select(i => i.Name).ToList();
        if (missing.Count > 0) { MessageBox.Show(this, "Relink or remove missing source images before output:\n" + string.Join("\n", missing), "Missing source", MessageBoxButton.OK, MessageBoxImage.Error); return false; }
        if (_layout.Warnings.Count > 0 && MessageBox.Show(this, string.Join(Environment.NewLine, _layout.Warnings) + "\n\nContinue with the selected dimensions?", "Quality review", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return false;
        return true;
    }
    private void Print_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidateOutput()) return;
        var dialog = new PrintDialog();
        try
        {
            if (PrinterBox.SelectedItem is string s && s != "(Choose printer)") dialog.PrintQueue = new LocalPrintServer().GetPrintQueue(s);
            dialog.PrintTicket ??= new PrintTicket();
            _job.ApplyPaper(dialog.PrintTicket);
            var ok = dialog.ShowDialog(); if (ok != true) return;
            _job.ApplyPaper(dialog.PrintTicket ??= new PrintTicket());
            if (MessageBox.Show(this, $"Submit {_layout.PageCount} sheet(s) to {dialog.PrintQueue.Name}?\n\nPaper: {_job.PaperName} · {_job.PaperWidthMm:0.#} × {_job.PaperHeightMm:0.#} mm\nScaling: application requests native page size; driver scaling and borderless expansion cannot be verified here. Confirm 100% / Actual size in driver settings.\n\nSubmission will occur once. If status is uncertain, inspect the queue before deciding to reprint.", "Confirm print submission", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            var visuals = BuildPrintPages(_job, _layout, _tempDir);
            foreach (var v in visuals) dialog.PrintVisual(v, "Snap Quest Photo Print · Actual size");
            MessageBox.Show(this, "Print submission completed. Verify the first sheet with a ruler before running a production batch.", "Print submitted", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { MessageBox.Show(this, "Print submission failed or status is uncertain:\n" + ex.Message + "\n\nCheck the printer queue and paper before manually deciding whether to reprint. No automatic retry was made.", "Print status uncertain", MessageBoxButton.OK, MessageBoxImage.Error); }
    }
    internal static List<DrawingVisual> BuildPrintPages(PrintJob job, LayoutResult layout, string temp)
    {
        double u=96/25.4, pw=job.PaperWidthMm*u, ph=job.PaperHeightMm*u; var pages=new List<DrawingVisual>();
        for(int n=0;n<layout.PageCount;n++)
        {
            var v=new DrawingVisual();
            using(var dc=v.RenderOpen())
            {
                dc.DrawRectangle(Brushes.White,null,new Rect(0,0,pw,ph));
                foreach(var p in layout.Placements.Where(x=>x.Page==n))
                {
                    var f=ImagePipeline.RenderCropJpeg(p.Item,p.Width,p.Height,temp,p.AutoRotated); var bi=new BitmapImage(); bi.BeginInit(); bi.CacheOption=BitmapCacheOption.OnLoad; bi.UriSource=new Uri(Path.GetFullPath(f)); bi.EndInit(); bi.Freeze();
                    var r=new Rect(p.X*u,p.Y*u,p.Width*u,p.Height*u); dc.DrawImage(bi,r);
                    if (job.PrintPhotoBorder)
                    {
                        double stroke = LayoutEngine.BorderMm * u;
                        r.Inflate(-stroke / 2, -stroke / 2);
                        dc.DrawRectangle(null, new Pen(Brushes.Black, stroke), r);
                    }
                    if(job.CutMarks) DrawMarkGeometry(dc,p,u,ph);
                }
            }
            pages.Add(v);
        }
        return pages;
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
            if(w.Preset is SizePreset p) { _presets.Add(p); _store.SetSetting("size-presets",JsonSerializer.Serialize(_presets.Where(x=>!new[]{"4R · 4 × 6 in","5R · 5 × 7 in","ID · 1 × 1 in","ID · 2 × 2 in","ID · 35 × 45 mm","Calling card · 90 × 54 mm","Calling card · 3.5 × 2 in","Custom"}.Contains(x.Name)))); PresetBox.ItemsSource=null; PresetBox.ItemsSource=_presets; PresetBox.DisplayMemberPath="Name"; PresetBox.SelectedItem=p; }
            if(w.Paper is PaperPreset q)
            {
                if (_papers.Any(p => p.Name.Equals(q.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    MessageBox.Show(this, "That paper name already exists. Use a unique name.");
                    return;
                }
                _papers.Add(q); _store.SetSetting("paper-sizes",JsonSerializer.Serialize(_papers.Where(x=>!new[]{"A4","US Letter","4 × 6 in stock","5 × 7 in stock","Custom"}.Contains(x.Name)))); PaperBox.ItemsSource=null; PaperBox.ItemsSource=_papers; PaperBox.DisplayMemberPath="Name"; PaperBox.SelectedItem=q; }
        }
    }
    private void Calibration_Click(object sender, RoutedEventArgs e)
    {
        var file=Path.Combine(_tempDir,"calibration-proof.pdf");
        try { PdfExporter.WriteCalibration(_job.PaperWidthMm,_job.PaperHeightMm,file); var dlg=new SaveFileDialog {Filter="PDF document|*.pdf",FileName=$"Calibration-{_job.PaperName}.pdf"}; if(dlg.ShowDialog(this)==true) File.Copy(file,dlg.FileName,true); MessageBox.Show(this,"Print this proof at Actual size / 100%. Measure the labeled horizontal and vertical references with a ruler. Save measurements to the printer profile only after verifying a second proof.","Calibration proof",MessageBoxButton.OK,MessageBoxImage.Information); }
        catch(Exception ex){MessageBox.Show(this,ex.Message,"Calibration proof failed");}
    }
    private static string? AskText(string title,string label,string initial)
    { var w=new TextPromptWindow(title,label,initial); return w.ShowDialog()==true?w.Value:null; }
    protected override void OnClosed(EventArgs e) { _store.Dispose(); base.OnClosed(e); }
}
