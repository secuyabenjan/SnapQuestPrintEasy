using SnapQuestPhotoPrint.Core;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SnapQuestPhotoPrint;

/// <summary>The one question before printing: what will print, where, with which settings, and anything to check first.</summary>
internal sealed class PrintWindow : Window
{
    private readonly PrintJob _job;
    private readonly int _pages, _page;
    private readonly PrinterProfile? _profile;
    private readonly List<string> _warnings;
    private readonly TextBlock _to = Text(15, true), _settings = Text(13, true), _paper = Text(12), _check = Text(12);
    private readonly Border _checkBox = new() { Background = new SolidColorBrush(Color.FromRgb(255, 247, 226)), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 10, 12, 4), Margin = new Thickness(0, 6, 0, 10) };
    private readonly RadioButton _all = new() { IsChecked = true, Margin = new Thickness(0, 4, 0, 4) }, _one = new() { Margin = new Thickness(0, 4, 0, 4) };
    private readonly Button _print = new() { IsDefault = true, Background = new SolidColorBrush(Color.FromRgb(23, 59, 43)), Foreground = Brushes.White, Padding = new Thickness(22, 10, 22, 10), FontSize = 15, FontWeight = FontWeights.SemiBold };
    private bool _changed;
    public PreparedPrint Prepared { get; private set; }
    public IReadOnlyList<int> Sheets => _one.IsChecked == true ? [_page] : [.. Enumerable.Range(0, _pages)];

    public PrintWindow(PrintJob job, int pages, int page, PreparedPrint prepared, PrinterProfile? profile, List<string> warnings)
    {
        _job = job; _pages = pages; _page = page; _profile = profile; _warnings = warnings; Prepared = prepared;
        Title = "Print"; Width = 500; SizeToContent = SizeToContent.Height; MaxHeight = 720; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = Brushes.White;
        var p = new StackPanel { Margin = new Thickness(22) }; foreach (var t in new[] { _to, _settings, _paper }) p.Children.Add(t);
        if (pages > 1) { _all.Content = $"All {pages} pages"; _one.Content = $"Only page {page + 1} (the one on screen)"; p.Children.Add(_all); p.Children.Add(_one); _all.Checked += (s, e) => Summarize(); _one.Checked += (s, e) => Summarize(); }
        _checkBox.Child = new ScrollViewer { Content = _check, MaxHeight = 230, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; p.Children.Add(_checkBox);
        var row = new DockPanel { Margin = new Thickness(0, 10, 0, 0), LastChildFill = false };
        var windows = new Button { Content = "Printer window…", Padding = new Thickness(12, 10, 12, 10), ToolTip = "Open the Windows print window to change something for this print only" }; windows.Click += (s, e) => OpenWindowsDialog();
        var cancel = new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 8, 0) }; _print.Click += (s, e) => DialogResult = true;
        DockPanel.SetDock(windows, Dock.Left); DockPanel.SetDock(_print, Dock.Right); DockPanel.SetDock(cancel, Dock.Right); row.Children.Add(windows); row.Children.Add(_print); row.Children.Add(cancel);
        p.Children.Add(row); Content = p; Summarize();
    }
    private static TextBlock Text(double size, bool bold = false) => new() { FontSize = size, TextWrapping = TextWrapping.Wrap, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Foreground = new SolidColorBrush(Color.FromRgb(36, 46, 62)), Margin = new Thickness(0, 0, 0, 6) };

    private void Summarize()
    {
        int n = Sheets.Count; _to.Text = $"{n} sheet{(n == 1 ? "" : "s")} on {Prepared.Printer}"; _print.Content = $"Print {n} sheet{(n == 1 ? "" : "s")}";
        bool own = _profile is not null && _profile.PrinterName.Equals(Prepared.Printer, StringComparison.OrdinalIgnoreCase);
        _settings.Text = _changed ? "Settings chosen in the printer window" : own ? _profile!.SettingsText : "Printer's own default settings";
        _paper.Text = $"Load {_job.PaperName} paper · {_job.PaperWidthMm:0.#} × {_job.PaperHeightMm:0.#} mm · {(_job.Landscape ? "Landscape" : "Portrait")}";
        var status = PrinterProfile.Check(_profile, Prepared.Printer, _job); var list = Prepared.Problems.Concat(_warnings).ToList(); if (status.Warn) list.Add(status.Text);
        if (!own || _changed) list.Add("Keep the printer's scaling at 100% / Actual size.");
        _check.Text = "Check first\n• " + string.Join("\n• ", list.Take(12)) + (list.Count > 12 ? $"\n• and {list.Count - 12} more" : ""); _checkBox.Visibility = list.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
    private void OpenWindowsDialog()
    {
        try
        {
            using var server = new LocalPrintServer(); var dialog = new PrintDialog { PrintQueue = server.GetPrintQueue(Prepared.Printer) }; dialog.PrintTicket = PrinterDriver.FromXml(Prepared.TicketXml);
            if (dialog.ShowDialog() != true) return;
            var ticket = dialog.PrintTicket; ticket.PageOrientation = _job.Landscape ? PageOrientation.Landscape : PageOrientation.Portrait; ticket.CopyCount = 1; var xml = PrinterDriver.ToXml(ticket);
            Prepared = new(dialog.PrintQueue.Name, xml, PrinterDriver.PaperProblem(xml, _job) is string problem ? [problem] : []); _changed = true; Summarize();
        }
        catch (Exception ex) { MessageBox.Show(this, "The printer window could not be opened: " + ex.Message, "Printer window", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
}
