using SnapQuestPhotoPrint.Core;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SnapQuestPhotoPrint;

/// <summary>Design reusable sheets by placing photo slots. All positions are stored in millimetres.</summary>
internal sealed class TemplatesWindow : Window
{
    private static readonly Brush Green = new SolidColorBrush(Color.FromRgb(23, 59, 43)), Ink = new SolidColorBrush(Color.FromRgb(68, 80, 100));
    private readonly LocalStore _store;
    private readonly List<PaperPreset> _papers;
    private readonly ListBox _list = new() { DisplayMemberPath = "Name", Margin = new Thickness(0, 8, 0, 8) };
    private readonly Canvas _canvas = new() { Background = Brushes.White, Focusable = true, ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FocusVisualStyle = null };
    private readonly Border _stage = new() { Background = new SolidColorBrush(Color.FromRgb(233, 237, 242)), Padding = new Thickness(16) };
    private readonly TextBox _name = Box(), _newW = Box("50.8"), _newH = Box("50.8"), _gap = Box("9"), _cols = Box(), _rows = Box(), _x = Box(), _y = Box(), _w = Box(), _h = Box(), _label = Box();
    private readonly ComboBox _paper = Combo(), _orientation = Combo(), _size = Combo();
    private readonly CheckBox _marks = new() { Content = "Cut marks", Margin = new Thickness(0, 0, 14, 8) }, _shared = new() { Content = "Shared cut lines (photos can touch)", Margin = new Thickness(0, 0, 0, 8) }, _border = new() { Content = "Photo border", Margin = new Thickness(0, 0, 0, 8) }, _turn = new() { Content = "Turn photo sideways in this slot", Margin = new Thickness(0, 0, 0, 8) };
    private readonly StackPanel _slotPanel = new();
    private readonly TextBlock _slotTitle = Heading(""), _status = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 10, 0, 10) };
    private readonly Stack<string> _undo = new();
    private SheetTemplate _t = new();
    private string _savedJson = "", _lastEdit = "";
    private int _selected = -1;
    private bool _loading;
    private double _scale = 1;
    private (Point At, double X, double Y)? _drag;
    /// <summary>Templates saved here, so a job using one can take the new version.</summary>
    public HashSet<string> SavedIds { get; } = [];
    public SheetTemplate? Chosen { get; private set; }

    public TemplatesWindow(LocalStore store, List<PaperPreset> papers, List<SizePreset> sizes, string? selectId)
    {
        _store = store; _papers = papers;
        Title = "Sheet templates"; Width = 1180; Height = 820; MinWidth = 960; MinHeight = 620; WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = Brushes.White;
        _paper.ItemsSource = papers; _paper.DisplayMemberPath = "Name"; _size.ItemsSource = sizes; _size.DisplayMemberPath = "Name"; _orientation.ItemsSource = new[] { "Portrait", "Landscape" };

        var left = new DockPanel { Width = 210, Margin = new Thickness(0, 0, 14, 0) };
        var add = Action("＋ New template", () => { if (Leave()) New(); }); DockPanel.SetDock(add, Dock.Top); left.Children.Add(add);
        var bottom = new WrapPanel(); bottom.Children.Add(Action("Duplicate", Duplicate)); bottom.Children.Add(Action("Delete", Delete)); DockPanel.SetDock(bottom, Dock.Bottom); left.Children.Add(bottom); left.Children.Add(_list);

        var form = new StackPanel { Width = 290 };
        form.Children.Add(Heading("1 · SHEET")); Add(form, "Template name", _name);
        var sheet = Pair(); Add(sheet, "Paper size", _paper, 8); Add(sheet, "Orientation", _orientation); form.Children.Add(sheet);
        var finish = new WrapPanel(); finish.Children.Add(_marks); finish.Children.Add(_border); form.Children.Add(finish); form.Children.Add(_shared);
        form.Children.Add(Heading("2 · ADD PHOTO SLOTS")); Add(form, "Photo size", _size);
        var dims = Pair(); Add(dims, "Width (mm)", _newW, 8); Add(dims, "Height (mm)", _newH); form.Children.Add(dims);
        form.Children.Add(Action("Add one slot", AddSlot));
        var fill = new UniformGrid { Columns = 3, Margin = new Thickness(0, 8, 0, 0) }; Add(fill, "Gap (mm)", _gap, 8); Add(fill, "Columns", _cols, 8); Add(fill, "Rows", _rows); form.Children.Add(fill);
        _cols.ToolTip = _rows.ToolTip = "Leave blank to fit as many as possible.";
        form.Children.Add(Action("Fill sheet (replaces all slots)", Fill));
        _slotPanel.Margin = new Thickness(0, 14, 0, 0); _slotPanel.Children.Add(_slotTitle);
        var at = Pair(); Add(at, "From left (mm)", _x, 8); Add(at, "From top (mm)", _y); Add(at, "Width (mm)", _w, 8); Add(at, "Height (mm)", _h); _slotPanel.Children.Add(at);
        Add(_slotPanel, "Label (does not print)", _label); _slotPanel.Children.Add(_turn);
        var slotRow = new WrapPanel(); slotRow.Children.Add(Action("Duplicate slot", DuplicateSlot)); slotRow.Children.Add(Action("Delete slot", DeleteSlot)); _slotPanel.Children.Add(slotRow);
        form.Children.Add(_slotPanel);

        var footer = new StackPanel { Width = 290 }; footer.Children.Add(_status);
        var row = new WrapPanel(); row.Children.Add(Action("Undo", Undo)); row.Children.Add(Action("Save", () => Save())); row.Children.Add(Action("Save and use", () => { if (Save()) { Chosen = _t; Close(); } }, true)); footer.Children.Add(row);
        var right = new DockPanel { Margin = new Thickness(14, 0, 0, 0) }; DockPanel.SetDock(footer, Dock.Bottom); right.Children.Add(footer);
        right.Children.Add(new ScrollViewer { Content = form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });

        var middle = new DockPanel(); var hint = new TextBlock { Text = "Drag to move · Arrow keys move 0.5 mm, with Shift 5 mm · Delete removes · Photos fill slots in number order", FontSize = 11, Foreground = Ink, Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
        DockPanel.SetDock(hint, Dock.Bottom); middle.Children.Add(hint); _stage.Child = _canvas; middle.Children.Add(_stage);
        var root = new DockPanel { Margin = new Thickness(18) }; DockPanel.SetDock(left, Dock.Left); DockPanel.SetDock(right, Dock.Right); root.Children.Add(left); root.Children.Add(right); root.Children.Add(middle); Content = root;

        _list.SelectionChanged += (s, e) => { if (_loading || _list.SelectedItem is not SheetTemplate t || t.Id == _t.Id) return; if (Leave()) Show(t); else Reload(_t.Id); };
        _stage.SizeChanged += (s, e) => Draw();
        _name.TextChanged += (s, e) => Edit("name", () => _t.Name = _name.Text);
        _paper.SelectionChanged += (s, e) => SetPaper(); _orientation.SelectionChanged += (s, e) => SetPaper();
        _size.SelectionChanged += (s, e) => { if (_size.SelectedItem is SizePreset p) { _newW.Text = Number(p.WidthMm); _newH.Text = Number(p.HeightMm); } };
        foreach (var c in new[] { _marks, _border }) c.Click += (s, e) => Edit("", () => { _t.CutMarks = _marks.IsChecked == true; _t.PrintPhotoBorder = _border.IsChecked == true; });
        _shared.Click += (s, e) => { Edit("", () => _t.SharedCutLines = _shared.IsChecked == true); _gap.Text = _t.SharedCutLines ? "0" : "9"; };
        _turn.Click += (s, e) => Edit("", () => Slot!.Rotation = _turn.IsChecked == true ? 90 : 0);
        _label.TextChanged += (s, e) => { if (Slot is TemplateSlot t) Edit("label" + _selected, () => t.Label = _label.Text); };
        Bind(_x, (t, v) => t.X = v); Bind(_y, (t, v) => t.Y = v); Bind(_w, (t, v) => t.Width = v); Bind(_h, (t, v) => t.Height = v);
        _canvas.MouseLeftButtonDown += (s, e) => { _canvas.Focus(); Select(-1); };
        _canvas.MouseMove += (s, e) => { if (_drag is { } d && Slot is not null) { var p = e.GetPosition(_canvas); Move(d.X + (p.X - d.At.X) / _scale, d.Y + (p.Y - d.At.Y) / _scale, "drag"); } };
        _canvas.MouseLeftButtonUp += (s, e) => EndDrag(); _canvas.LostMouseCapture += (s, e) => _drag = null;
        _canvas.PreviewKeyDown += Canvas_KeyDown;
        PreviewKeyDown += (s, e) => { if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control && e.OriginalSource is not TextBox) { Undo(); e.Handled = true; } };
        Closing += (s, e) => { if (Chosen is null && !Leave()) e.Cancel = true; };
        _size.SelectedItem = sizes.FirstOrDefault(p => p.WidthMm == 50.8 && p.HeightMm == 50.8) ?? sizes[0];
        Reload(selectId); if (_list.SelectedItem is SheetTemplate first) Show(first); else New();
    }

    private static TextBox Box(string text = "") => new() { Text = text, Margin = new Thickness(0, 2, 0, 7), Padding = new Thickness(5, 3, 5, 3) };
    private static ComboBox Combo() => new() { Margin = new Thickness(0, 2, 0, 7), Padding = new Thickness(5, 3, 5, 3) };
    private static UniformGrid Pair() => new() { Columns = 2 };
    private static TextBlock Heading(string text) => new() { Text = text, FontWeight = FontWeights.Bold, Foreground = Brushes.DimGray, Margin = new Thickness(0, 4, 0, 6) };
    private static Button Action(string text, Action run, bool main = false)
    {
        var b = new Button { Content = text, Padding = new Thickness(11, 5, 11, 5), Margin = new Thickness(0, 0, 6, 4), HorizontalAlignment = HorizontalAlignment.Left };
        if (main) { b.Background = Green; b.Foreground = Brushes.White; }
        b.Click += (s, e) => run(); return b;
    }
    private static void Add(Panel to, string label, Control box, double right = 0)
    { var p = new StackPanel { Margin = new Thickness(0, 0, right, 0) }; p.Children.Add(new TextBlock { Text = label, FontSize = 11, Foreground = Ink }); p.Children.Add(box); to.Children.Add(p); }
    private static string Number(double v) => v.ToString("0.###");
    private static bool Read(TextBox box, out double v) => double.TryParse(box.Text, NumberStyles.Float, null, out v) && double.IsFinite(v);

    private TemplateSlot? Slot => _selected >= 0 && _selected < _t.Slots.Count ? _t.Slots[_selected] : null;
    private void Bind(TextBox box, Action<TemplateSlot, double> set) => box.TextChanged += (s, e) =>
    { if (!_loading && Slot is TemplateSlot t && Read(box, out var v)) Edit($"box{box.GetHashCode()}-{_selected}", () => set(t, v)); };

    // Typing, dragging or nudging the same thing counts as one undo step; an empty key always starts a new one.
    private void Edit(string key, Action change)
    {
        if (_loading) return;
        if (key.Length == 0 || key != _lastEdit) _undo.Push(JsonSerializer.Serialize(_t));
        _lastEdit = key; change(); Draw();
    }
    private void Undo()
    {
        if (_undo.Count == 0) return; var id = _t.Id; int keep = _selected;
        _t = JsonSerializer.Deserialize<SheetTemplate>(_undo.Pop())!; _t.Id = id; _lastEdit = ""; _selected = keep < _t.Slots.Count ? keep : -1; Fields(); Draw();
    }
    private void Reload(string? id)
    {
        _loading = true; var all = _store.ListTemplates(); _list.ItemsSource = all; _list.SelectedItem = all.FirstOrDefault(t => t.Id == id) ?? (id is null ? all.FirstOrDefault() : null); _loading = false;
    }
    private void New() { Reload("new"); Show(new SheetTemplate { Name = "New template" }); }
    private void Show(SheetTemplate t)
    {
        _t = t.Copy(); _savedJson = JsonSerializer.Serialize(_t); _undo.Clear(); _lastEdit = ""; _selected = -1; Fields(); Draw();
    }
    private void Fields()
    {
        _loading = true;
        _name.Text = _t.Name; _paper.SelectedItem = _papers.FirstOrDefault(p => p.Name == _t.PaperName); _orientation.SelectedIndex = _t.PaperWidthMm > _t.PaperHeightMm ? 1 : 0;
        _marks.IsChecked = _t.CutMarks; _border.IsChecked = _t.PrintPhotoBorder; _shared.IsChecked = _t.SharedCutLines; _loading = false; SlotFields();
    }
    private void SlotFields()
    {
        _loading = true; _slotPanel.IsEnabled = Slot is not null; _slotTitle.Text = Slot is null ? "SELECTED SLOT · click one on the sheet" : $"SELECTED SLOT · {_selected + 1}";
        if (Slot is TemplateSlot s) { _x.Text = Number(s.X); _y.Text = Number(s.Y); _w.Text = Number(s.Width); _h.Text = Number(s.Height); _label.Text = s.Label; _turn.IsChecked = s.Rotation % 180 != 0; }
        else { foreach (var b in new[] { _x, _y, _w, _h, _label }) b.Text = ""; _turn.IsChecked = false; }
        _loading = false;
    }
    private void Select(int index) { _selected = index; _lastEdit = ""; SlotFields(); Draw(); }
    private void SetPaper()
    {
        if (_loading || _paper.SelectedItem is not PaperPreset p) return;
        var job = new PrintJob(); job.SetPaper(p, _orientation.SelectedIndex == 1);
        Edit("", () => { _t.PaperName = p.Name; _t.PaperWidthMm = job.PaperWidthMm; _t.PaperHeightMm = job.PaperHeightMm; });
    }
    private bool NewSize(out double w, out double h) { h = 0; if (Read(_newW, out w) && Read(_newH, out h) && w >= 5 && h >= 5) return true; Say("Enter a photo width and height of at least 5 mm.", true); return false; }
    private void AddSlot()
    {
        if (!NewSize(out var w, out var h)) return;
        Edit("", () => _t.Slots.Add(_t.FreeSpot(w, h))); Select(_t.Slots.Count - 1);
    }
    private void Fill()
    {
        if (!NewSize(out var w, out var h)) return;
        if (!Read(_gap, out var gap) || gap < 0) { Say("Enter a gap of 0 mm or more.", true); return; }
        if (!Count(_cols, out int cols) || !Count(_rows, out int rows)) { Say("Columns and rows must be whole numbers, or blank to fit as many as possible.", true); return; }
        var slots = SheetTemplate.Grid(_t.PaperWidthMm, _t.PaperHeightMm, w, h, gap, _t.CutMarks ? LayoutEngine.MarkReachMm : 0, cols, rows);
        if (slots.Count == 0) { Say("That photo size does not fit on this sheet.", true); return; }
        Edit("", () => _t.Slots = slots); Select(-1);
        if (cols * rows > slots.Count || cols > 0 && slots.Count % cols != 0) Say($"Only {slots.Count} fit on this sheet.", true);
        static bool Count(TextBox b, out int n) { n = 0; return b.Text.Trim().Length == 0 || int.TryParse(b.Text, out n) && n is > 0 and <= 100; }
    }
    private void DuplicateSlot()
    {
        if (Slot is not TemplateSlot s) return; var copy = _t.FreeSpot(s.Width, s.Height); copy.Rotation = s.Rotation; copy.Label = s.Label;
        Edit("", () => _t.Slots.Add(copy)); Select(_t.Slots.Count - 1);
    }
    private void DeleteSlot() { if (Slot is TemplateSlot s) { Edit("", () => _t.Slots.Remove(s)); Select(-1); } }
    private void Move(double x, double y, string key) { if (Slot is TemplateSlot s) { var to = _t.Snap(s, x, y); if (to == (s.X, s.Y)) return; Edit(key, () => (s.X, s.Y) = to); SlotFields(); } }
    private void EndDrag() { _drag = null; _lastEdit = ""; _canvas.ReleaseMouseCapture(); }
    private void Canvas_KeyDown(object sender, KeyEventArgs e)
    {
        if (Slot is not TemplateSlot s) return;
        double step = Keyboard.Modifiers == ModifierKeys.Shift ? 5 : .5;
        var (dx, dy) = e.Key switch { Key.Left => (-step, 0d), Key.Right => (step, 0), Key.Up => (0, -step), Key.Down => (0, step), _ => (0d, 0d) };
        if (e.Key == Key.Delete) DeleteSlot(); else if (dx == 0 && dy == 0) return;
        else { Edit("nudge" + _selected, () => { s.X = Math.Round(s.X + dx, 3); s.Y = Math.Round(s.Y + dy, 3); }); SlotFields(); }
        e.Handled = true;
    }

    private void Draw()
    {
        double w = Math.Max(50, _stage.ActualWidth - 34), h = Math.Max(50, _stage.ActualHeight - 34); _scale = Math.Min(w / _t.PaperWidthMm, h / _t.PaperHeightMm);
        _canvas.Width = _t.PaperWidthMm * _scale; _canvas.Height = _t.PaperHeightMm * _scale; _canvas.Children.Clear();
        _shared.IsEnabled = _t.CutMarks; bool shared = _t.CutMarks && _t.SharedCutLines;
        for (int i = 0; i < _t.Slots.Count; i++)
        {
            int index = i; var s = _t.Slots[i]; bool on = i == _selected; if (!(s.Width > 0 && s.Height > 0)) continue;
            var text = new TextBlock { Text = $"{i + 1}{(s.Label.Length > 0 ? " · " + s.Label : "")}\n{Number(s.Width)} × {Number(s.Height)}{(s.Rotation % 180 != 0 ? "\nsideways" : "")}", FontSize = 11, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = Ink };
            var box = new Border { Width = s.Width * _scale, Height = s.Height * _scale, Child = text, Cursor = Cursors.SizeAll, Background = new SolidColorBrush(on ? Color.FromRgb(215, 233, 222) : Color.FromRgb(240, 244, 248)), BorderBrush = on ? Green : Brushes.SlateGray, BorderThickness = new Thickness(on ? 2 : 1) };
            box.MouseLeftButtonDown += (o, e) => { _canvas.Focus(); Select(index); _drag = (e.GetPosition(_canvas), s.X, s.Y); _canvas.CaptureMouse(); e.Handled = true; };
            Canvas.SetLeft(box, s.X * _scale); Canvas.SetTop(box, s.Y * _scale); _canvas.Children.Add(box);
            if (_t.CutMarks && !shared) foreach (var xx in new[] { s.X, s.X + s.Width }) foreach (var yy in new[] { s.Y, s.Y + s.Height })
            {
                double sx = xx == s.X ? -1 : 1, sy = yy == s.Y ? -1 : 1, g = LayoutEngine.MarkGapMm, r = LayoutEngine.MarkReachMm;
                Line(xx + sx * g, yy, xx + sx * r, yy); Line(xx, yy + sy * g, xx, yy + sy * r);
            }
        }
        if (shared && _t.Slots.Count > 0 && _t.LinesUp) foreach (var l in LayoutEngine.SharedLines(0, _t.Rects, _t.PaperWidthMm, _t.PaperHeightMm)) Line(l.X1, l.Y1, l.X2, l.Y2);
        void Line(double x1, double y1, double x2, double y2) => _canvas.Children.Add(new Line { X1 = x1 * _scale, Y1 = y1 * _scale, X2 = x2 * _scale, Y2 = y2 * _scale, Stroke = Brushes.Black, StrokeThickness = .6, IsHitTestVisible = false });
        var errors = _t.Validate();
        if (errors.Count > 0) Say("Fix before saving\n• " + string.Join("\n• ", errors.Take(4)) + (errors.Count > 4 ? $"\n• and {errors.Count - 4} more" : ""), true);
        else Say($"✓ {_t.Slots.Count} slot{(_t.Slots.Count == 1 ? "" : "s")} ready{(_t.NeedsBorderless ? "\n! Some slots are very close to the paper edge. Use borderless printing." : "")}{(shared && !_t.LinesUp ? "\n! Slots do not line up in a grid, so shared cut lines will not print." : "")}");
    }
    private void Say(string text, bool problem = false) { _status.Text = text; _status.Foreground = problem ? Brushes.Firebrick : new SolidColorBrush(Color.FromRgb(40, 100, 68)); }

    private bool Save()
    {
        _t.Name = _t.Name.Trim(); if (_t.Name.Length == 0) { Say("Enter a template name.", true); return false; }
        if (_t.Validate().Count > 0) { Draw(); return false; }
        if (_store.ListTemplates().Any(t => t.Id != _t.Id && t.Name.Equals(_t.Name, StringComparison.OrdinalIgnoreCase))) { Say("Another template already has that name.", true); return false; }
        _store.SaveTemplate(_t); SavedIds.Add(_t.Id); _savedJson = JsonSerializer.Serialize(_t); Reload(_t.Id); Say("Template saved."); return true;
    }
    private bool Leave()
    {
        if (JsonSerializer.Serialize(_t) == _savedJson) return true;
        var answer = MessageBox.Show(this, $"Save changes to “{_t.Name}”?", "Unsaved template", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        return answer == MessageBoxResult.No || answer == MessageBoxResult.Yes && Save();
    }
    private void Duplicate()
    {
        if (!Leave()) return; var source = _store.ListTemplates().FirstOrDefault(t => t.Id == _t.Id); if (source is null) { Say("Save this template before duplicating it.", true); return; }
        var names = _store.ListTemplates().Select(t => t.Name).ToHashSet(StringComparer.OrdinalIgnoreCase); string name = source.Name + " (copy)"; for (int n = 2; names.Contains(name); n++) name = $"{source.Name} (copy {n})";
        source.Id = Guid.NewGuid().ToString("N"); source.Name = name; _store.SaveTemplate(source); Reload(source.Id); Show(source);
    }
    private void Delete()
    {
        bool stored = _store.ListTemplates().Any(t => t.Id == _t.Id);
        if (stored)
        {
            if (MessageBox.Show(this, $"Delete the template “{_t.Name}”? Saved jobs that use it keep their own copy.", "Delete template?", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            _store.DeleteTemplate(_t.Id);
        }
        Reload(null); if (_list.SelectedItem is SheetTemplate t) Show(t); else New();
    }
}
