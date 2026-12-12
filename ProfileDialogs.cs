using Microsoft.Win32;
using SnapQuestPhotoPrint.Core;
using System.Globalization;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SnapQuestPhotoPrint;

/// <summary>Set up one profile per printer, paper and finish, then calibrate it with two printed proofs.</summary>
internal sealed class ProfilesWindow : Window
{
    private readonly LocalStore _store;
    private readonly List<PaperPreset> _papers;
    private readonly PrintJob _job;
    private readonly string _printer;
    private readonly ListBox _list = new() { DisplayMemberPath = "Name", MinHeight = 300 };
    private readonly TextBox _name = Box(), _notes = Box(), _h = Box(), _v = Box(), _left = Box(), _top = Box();
    private readonly ComboBox _printerBox = new() { Margin = new Thickness(0, 3, 0, 8), Padding = new Thickness(6, 4, 6, 4) };
    private readonly ComboBox _paperBox = new() { Margin = new Thickness(0, 3, 0, 8), Padding = new Thickness(6, 4, 6, 4), DisplayMemberPath = "Name" };
    private readonly ComboBox _orientation = new() { Margin = new Thickness(0, 3, 0, 8), Padding = new Thickness(6, 4, 6, 4), ItemsSource = new[] { "Portrait", "Landscape" } };
    private readonly CheckBox _borderless = new() { Content = "Borderless printing is on in the printer settings", Margin = new Thickness(0, 2, 0, 10) };
    private readonly TextBlock _step = Text(13), _corrections = Text(11), _message = Text(12), _hLabel = Text(11), _vLabel = Text(11);
    private readonly StackPanel _calibration = new();
    private readonly Button _delete;
    private PrinterProfile _profile = new();
    private bool _saved;
    public PrinterProfile? LastSaved { get; private set; }

    public ProfilesWindow(LocalStore store, List<PaperPreset> papers, List<string> printers, string printer, PrintJob job, string? selectId)
    {
        _store = store; _papers = papers; _job = job; _printer = printers.Contains(printer) ? printer : printers.FirstOrDefault() ?? "";
        Title = "Printer profiles and calibration"; Width = 820; Height = 760; MinWidth = 700; WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = Brushes.White;
        _printerBox.ItemsSource = printers.Concat(store.ListProfiles().Select(p => p.PrinterName)).Distinct().ToList(); _paperBox.ItemsSource = papers;

        var left = new DockPanel { Width = 220, Margin = new Thickness(0, 0, 18, 0) };
        var add = Action("＋ New profile", New); DockPanel.SetDock(add, Dock.Top); left.Children.Add(add);
        _delete = Action("Delete profile", Delete); DockPanel.SetDock(_delete, Dock.Bottom); left.Children.Add(_delete);
        _list.Margin = new Thickness(0, 8, 0, 8); left.Children.Add(_list);

        var form = new StackPanel();
        form.Children.Add(Heading("PRINTER SETUP"));
        Add(form, "Profile name", _name); Add(form, "Printer", _printerBox);
        var paper = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
        Add(paper, "Paper size", _paperBox, 8); Add(paper, "Orientation", _orientation); form.Children.Add(paper);
        Add(form, "Paper type and driver settings to use (for your notes)", _notes); form.Children.Add(_borderless);
        form.Children.Add(Action("Save profile", SaveSetup));
        form.Children.Add(new Separator { Margin = new Thickness(0, 14, 0, 12) });

        _calibration.Children.Add(Heading("CALIBRATION")); _calibration.Children.Add(_step); _calibration.Children.Add(_corrections);
        var proof = new WrapPanel { Margin = new Thickness(0, 4, 0, 10) };
        proof.Children.Add(Action("Print proof…", PrintProof)); proof.Children.Add(Action("Save proof as PDF…", ExportProof)); _calibration.Children.Add(proof);
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
        Add(grid, _hLabel, _h, 8); Add(grid, _vLabel, _v);
        Add(grid, $"Left paper edge to corner mark (should be {CalibrationProof.MarkMm:0} mm)", _left, 8); Add(grid, $"Top paper edge to corner mark (should be {CalibrationProof.MarkMm:0} mm)", _top);
        _calibration.Children.Add(grid);
        var row = new WrapPanel(); row.Children.Add(Action("Save measurements", SaveMeasurements, true)); row.Children.Add(Action("Start calibration over", StartOver)); _calibration.Children.Add(row);
        form.Children.Add(_calibration); _message.Margin = new Thickness(0, 12, 0, 0); _message.FontWeight = FontWeights.SemiBold; form.Children.Add(_message);

        var root = new DockPanel { Margin = new Thickness(20) }; DockPanel.SetDock(left, Dock.Left); root.Children.Add(left);
        root.Children.Add(new ScrollViewer { Content = form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }); Content = root;
        _list.SelectionChanged += (s, e) => { if (_list.SelectedItem is PrinterProfile p && p.Id != _profile.Id) Show(p, true); };
        Reload(selectId); if (_list.SelectedItem is null) New();
    }

    private static TextBox Box() => new() { Margin = new Thickness(0, 3, 0, 8), Padding = new Thickness(6, 4, 6, 4) };
    private static TextBlock Text(double size) => new() { FontSize = size, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(68, 80, 100)), Margin = new Thickness(0, 0, 0, 6) };
    private static TextBlock Heading(string text) => new() { Text = text, FontWeight = FontWeights.Bold, Foreground = Brushes.DimGray, Margin = new Thickness(0, 0, 0, 8) };
    private static Button Action(string text, Action run, bool main = false)
    {
        var b = new Button { Content = text, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 0), HorizontalAlignment = HorizontalAlignment.Left };
        if (main) { b.Background = new SolidColorBrush(Color.FromRgb(23, 59, 43)); b.Foreground = Brushes.White; }
        b.Click += (s, e) => run(); return b;
    }
    private static void Add(Panel to, string label, Control box, double right = 0) { var t = Text(11); t.Text = label; Add(to, t, box, right); }
    private static void Add(Panel to, TextBlock label, Control box, double right = 0)
    {
        label.Margin = new Thickness(0); var p = new StackPanel { Margin = new Thickness(0, 0, right, 0), VerticalAlignment = VerticalAlignment.Bottom };
        p.Children.Add(label); p.Children.Add(box); to.Children.Add(p);
    }

    private void Reload(string? selectId)
    {
        var all = _store.ListProfiles(); _list.ItemsSource = all;
        _list.SelectedItem = all.FirstOrDefault(p => p.Id == selectId) ?? all.FirstOrDefault(p => p.PrinterName == _printer);
    }
    private void New()
    {
        _list.SelectedItem = null;
        var p = new PrinterProfile { PrinterName = _printer, PaperName = _job.PaperName, PaperWidthMm = _job.PaperWidthMm, PaperHeightMm = _job.PaperHeightMm };
        p.Name = $"{(_printer.Length > 0 ? _printer : "Printer")} · {p.PaperText}"; Show(p, false);
    }
    private void Show(PrinterProfile p, bool saved)
    {
        _profile = p; _saved = saved; _message.Text = "";
        _name.Text = p.Name; _notes.Text = p.MediaNotes; _borderless.IsChecked = p.Borderless; _printerBox.SelectedItem = p.PrinterName;
        _paperBox.SelectedItem = _papers.FirstOrDefault(x => x.Name == p.PaperName) ?? _papers[0]; _orientation.SelectedIndex = p.PaperWidthMm > p.PaperHeightMm ? 1 : 0;
        ShowCalibration();
    }
    private void ShowCalibration()
    {
        _calibration.IsEnabled = _saved; _delete.IsEnabled = _saved;
        var proof = new CalibrationProof(_profile.PaperWidthMm, _profile.PaperHeightMm);
        _hLabel.Text = $"Horizontal bar length (should be {proof.HorizontalMm:0.#} mm)"; _vLabel.Text = $"Vertical bar length (should be {proof.VerticalMm:0.#} mm)";
        _h.Text = _v.Text = _left.Text = _top.Text = "";
        _step.Text = !_saved ? "Save the profile first. Then you can calibrate it." : _profile.State switch
        {
            ProfileState.Unverified => "Step 1 of 2 · Print the first proof. Measure it with a ruler and enter the four readings below.",
            ProfileState.FirstProofMeasured => "Step 2 of 2 · Print a new check proof. Measure the NEW sheet, marked CHECK PROOF, and enter its readings.",
            _ => $"✓ Verified {_profile.LastMeasuredAt:d MMM yyyy}. To check again, print a new proof and enter its readings."
        };
        _corrections.Text = _profile.State == ProfileState.Unverified ? "No corrections saved yet." : _profile.CorrectionText;
    }
    private void SaveSetup()
    {
        if (_name.Text.Trim().Length == 0 || _printerBox.SelectedItem is not string printer || printer.Length == 0 || _paperBox.SelectedItem is not PaperPreset paper)
        { Say("Enter a name, then choose a printer and paper.", true); return; }
        var sheet = new PrintJob(); sheet.SetPaper(paper, _orientation.SelectedIndex == 1);
        var next = new PrinterProfile { PrinterName = printer, PaperWidthMm = sheet.PaperWidthMm, PaperHeightMm = sheet.PaperHeightMm, Borderless = _borderless.IsChecked == true };
        bool reset = _profile.State != ProfileState.Unverified && !_profile.SameSetup(next);
        if (reset && MessageBox.Show(this, "Changing the printer, paper, orientation or borderless setting clears this profile's calibration. Continue?", "Clear calibration?", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        if (reset) _profile.Reset();
        _profile.Name = _name.Text.Trim(); _profile.MediaNotes = _notes.Text.Trim(); _profile.PrinterName = printer; _profile.Borderless = next.Borderless;
        _profile.PaperName = paper.Name; _profile.PaperWidthMm = sheet.PaperWidthMm; _profile.PaperHeightMm = sheet.PaperHeightMm;
        Store(); Say("Profile saved.");
    }
    private void Store() { _store.SaveProfile(_profile); LastSaved = _profile; _saved = true; Reload(_profile.Id); ShowCalibration(); }
    private void Delete()
    {
        if (MessageBox.Show(this, $"Delete the profile “{_profile.Name}” and its calibration?", "Delete profile?", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        _store.DeleteProfile(_profile.Id); if (LastSaved?.Id == _profile.Id) LastSaved = null;
        Reload(null); if (_list.SelectedItem is null) New();
    }
    private void StartOver()
    {
        if (_profile.State != ProfileState.Unverified && MessageBox.Show(this, "Clear the saved corrections and start from the first proof?", "Start over?", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        _profile.Reset(); Store(); Say("Calibration cleared.");
    }
    // The first proof must show the printer's own error, so it never carries corrections.
    private PrintCorrection? ProofCorrection => _profile.State == ProfileState.Unverified ? null : _profile.Correction;
    private void PrintProof()
    {
        try
        {
            var dialog = new PrintDialog { PrintQueue = new LocalPrintServer().GetPrintQueue(_profile.PrinterName) };
            var sheet = new PrintJob { PaperWidthMm = _profile.PaperWidthMm, PaperHeightMm = _profile.PaperHeightMm };
            sheet.ApplyPaper(dialog.PrintTicket ??= new PrintTicket());
            if (dialog.ShowDialog() != true) return;
            if (!dialog.PrintQueue.Name.Equals(_profile.PrinterName, StringComparison.OrdinalIgnoreCase)) { Say($"Nothing was printed. This profile is for {_profile.PrinterName}.", true); return; }
            sheet.ApplyPaper(dialog.PrintTicket ??= new PrintTicket());
            dialog.PrintVisual(MainWindow.BuildCalibrationPage(_profile.PaperWidthMm, _profile.PaperHeightMm, ProofCorrection), "Snap Quest calibration proof");
            Say("Proof sent to the printer. Let it dry, then measure line centre to line centre.");
        }
        catch (Exception ex) { Say("The proof may not have printed: " + ex.Message, true); }
    }
    private void ExportProof()
    {
        var dlg = new SaveFileDialog { Filter = "PDF document|*.pdf", FileName = $"Calibration-{_profile.PaperName}.pdf" };
        if (dlg.ShowDialog(this) != true) return;
        try { PdfExporter.WriteCalibration(_profile.PaperWidthMm, _profile.PaperHeightMm, dlg.FileName, ProofCorrection); Say("Proof saved. Print it at Actual size / 100% on this printer."); }
        catch (Exception ex) { Say("The proof was not saved: " + ex.Message, true); }
    }
    private void SaveMeasurements()
    {
        var values = new double[4]; var boxes = new[] { _h, _v, _left, _top };
        for (int i = 0; i < 4; i++)
            if (!double.TryParse(boxes[i].Text, NumberStyles.Float, null, out values[i])) { Say("Enter all four readings in millimetres.", true); return; }
        var m = new ProofMeasurement(values[0], values[1], values[2], values[3]);
        if (PrinterProfile.CheckMeasurement(m, new CalibrationProof(_profile.PaperWidthMm, _profile.PaperHeightMm)) is string problem) { Say(problem, true); return; }
        bool first = _profile.State == ProfileState.Unverified;
        _profile.ApplyMeasurement(m, DateTime.Now); Store();
        if (_profile.State == ProfileState.Verified) Say($"✓ Verified. All readings are within {PrinterProfile.ToleranceMm} mm.");
        else Say(first ? "Corrections saved. Now print the check proof." : $"A reading was more than {PrinterProfile.ToleranceMm} mm off, so the corrections were updated. Print another check proof.", !first);
    }
    private void Say(string text, bool problem = false) { _message.Text = text; _message.Foreground = problem ? Brushes.Firebrick : new SolidColorBrush(Color.FromRgb(40, 100, 68)); _message.BringIntoView(); }
}
