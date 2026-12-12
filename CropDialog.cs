using SnapQuestPhotoPrint.Core;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace SnapQuestPhotoPrint;

/// <summary>Position, light, colour and ID guides for one photo. Works on a copy; nothing changes until Apply.</summary>
internal sealed class CropWindow : Window
{
    private const double StageSize = 500;
    private static readonly Brush Green = new SolidColorBrush(Color.FromRgb(23, 59, 43)), Ink = new SolidColorBrush(Color.FromRgb(68, 80, 100));
    public PhotoItem Item { get; }
    private readonly LocalStore? _store;
    private readonly double _w, _h;
    private readonly bool _slot;
    private readonly BitmapSource? _source;
    private readonly Image _preview = new() { Stretch = Stretch.Fill };
    private readonly Canvas _guides = new() { Background = Brushes.Transparent, ClipToBounds = true };
    private readonly Grid _photo = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Slider _zoom, _cx, _cy, _exposure, _brightness, _contrast, _saturation;
    private readonly CheckBox _fit = new() { Content = "Fit the whole photo (adds white borders)", Margin = new Thickness(0, 6, 0, 6) };
    private readonly CheckBox _show = new() { Content = "Show ID guides (never printed)", Margin = new Thickness(0, 0, 0, 6) };
    private readonly TextBox _headMin = Box(), _headMax = Box(), _eyeMin = Box(), _eyeMax = Box();
    private readonly TextBlock _hint = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, MinHeight = 48, Margin = new Thickness(0, 6, 0, 0) };
    private readonly StackPanel _guidePanel = new();
    private readonly Button _rotate, _levels;
    private IdGuide _guide;
    private IdGuide.Lines _lines;
    private bool _loading = true, _placed;
    private string? _drag;

    public CropWindow(PhotoItem original, double slotW = 0, double slotH = 0, LocalStore? store = null)
    {
        Item = System.Text.Json.JsonSerializer.Deserialize<PhotoItem>(System.Text.Json.JsonSerializer.Serialize(original))!; _store = store; _slot = slotW > 0 && slotH > 0;
        _w = _slot ? slotW : Item.FinishedWidthMm > 0 ? Item.FinishedWidthMm : 50.8; _h = _slot ? slotH : Item.FinishedHeightMm > 0 ? Item.FinishedHeightMm : 50.8;
        _guide = store?.GetIdGuide(_w, _h) ?? IdGuide.Standard(_w, _h); _lines = _guide.Start(PhotoH);
        // Sliders redraw constantly, so the dialog works from a smaller copy. Output always uses the full photo.
        try { _source = Smaller(ImagePipeline.Decode(Item.SourcePath)); } catch (Exception ex) { _hint.Text = "This photo cannot be shown: " + ex.Message; }
        Title = "Crop and adjust · " + original.Name; Width = 960; Height = 760; MinWidth = 900; MinHeight = 560; WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = Brushes.White;

        var side = new StackPanel { Width = 340 }; var a = Item.Adjust;
        side.Children.Add(Heading("POSITION"));
        _zoom = Row(side, "Zoom", 1, 3, Item.Zoom, "0.00"); _cx = Row(side, "Left / right", -1, 1, Item.CropX, "0.00"); _cy = Row(side, "Up / down", -1, 1, Item.CropY, "0.00");
        _fit.IsChecked = Item.FitMode; _fit.Click += (s, e) => Update(); side.Children.Add(_fit);
        _rotate = Action("", () => { Item.Rotation = (Item.Rotation + 90) % 360; _lines = _guide.Start(PhotoH); _placed = false; Update(); }); side.Children.Add(_rotate);
        side.Children.Add(Heading("LIGHT AND COLOUR"));
        _exposure = Row(side, "Exposure", -2, 2, a.Exposure, "+0.00;-0.00;0"); _brightness = Row(side, "Brightness", -100, 100, a.Brightness, "+0;-0;0"); _contrast = Row(side, "Contrast", -100, 100, a.Contrast, "+0;-0;0"); _saturation = Row(side, "Saturation", -100, 100, a.Saturation, "+0;-0;0");
        var buttons = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) }; _levels = Action("Auto levels", AutoLevels); buttons.Children.Add(_levels); buttons.Children.Add(Action("Reset light and colour", ResetAdjust)); side.Children.Add(buttons);
        side.Children.Add(Heading("ID PHOTO GUIDES")); side.Children.Add(_show);
        Range("Head height, chin to top (mm)", _headMin, _headMax); Range("Eyes, up from bottom edge (mm)", _eyeMin, _eyeMax);
        _guidePanel.Children.Add(Action("Use standard values", () => { _guide = IdGuide.Standard(_w, _h) with { Show = true }; _lines = _guide.Start(PhotoH); _placed = false; GuideFields(); Guides(); }));
        _guidePanel.Children.Add(_hint); side.Children.Add(_guidePanel);
        _show.IsChecked = _guide.Show; _show.Click += (s, e) => { _guide = _guide with { Show = _show.IsChecked == true }; Guides(); };
        foreach (var b in new[] { _headMin, _headMax, _eyeMin, _eyeMax }) b.TextChanged += (s, e) => ReadGuide();

        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        footer.Children.Add(Action("Cancel", Close)); footer.Children.Add(Action("Apply", Apply, true));
        var right = new DockPanel { Margin = new Thickness(18, 0, 0, 0) }; DockPanel.SetDock(footer, Dock.Bottom); right.Children.Add(footer); right.Children.Add(new ScrollViewer { Content = side, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        _photo.Children.Add(_preview); _photo.Children.Add(_guides);
        var stage = new Border { Background = new SolidColorBrush(Color.FromRgb(225, 230, 236)), MinWidth = StageSize + 20, Child = _photo };
        var root = new DockPanel { Margin = new Thickness(18) }; DockPanel.SetDock(right, Dock.Right); root.Children.Add(right); root.Children.Add(stage); Content = root;
        _guides.MouseMove += (s, e) => { if (_drag is not null) MoveLine(_drag, (_photo.Height - e.GetPosition(_guides).Y) / Scale); };
        _guides.MouseLeftButtonUp += (s, e) => _guides.ReleaseMouseCapture(); _guides.LostMouseCapture += (s, e) => _drag = null;
        _loading = false; GuideFields(); Update();
    }

    // Auto arrange turns the finished print with the photo; a template slot keeps its shape.
    private bool Turned => !_slot && Item.Rotation % 180 != 0;
    private double PhotoW => Turned ? _h : _w;
    private double PhotoH => Turned ? _w : _h;
    private double Scale => StageSize / Math.Max(PhotoW, PhotoH);

    private static TextBox Box() => new() { Width = 60, Padding = new Thickness(5, 3, 5, 3) };
    private static TextBlock Heading(string text) => new() { Text = text, FontWeight = FontWeights.Bold, Foreground = Brushes.DimGray, Margin = new Thickness(0, 10, 0, 6) };
    private static Button Action(string text, Action run, bool main = false)
    {
        var b = new Button { Content = text, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 8, 4), HorizontalAlignment = HorizontalAlignment.Left };
        if (main) { b.Background = Green; b.Foreground = Brushes.White; }
        b.Click += (s, e) => run(); return b;
    }
    private Slider Row(Panel to, string label, double min, double max, double value, string format)
    {
        var slider = new Slider { Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max), SmallChange = (max - min) / 100, LargeChange = (max - min) / 20, VerticalAlignment = VerticalAlignment.Center };
        var number = new TextBlock { Width = 44, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Text = slider.Value.ToString(format) };
        var name = new TextBlock { Text = label, Width = 90, VerticalAlignment = VerticalAlignment.Center, Foreground = Ink };
        var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) }; DockPanel.SetDock(name, Dock.Left); DockPanel.SetDock(number, Dock.Right); row.Children.Add(name); row.Children.Add(number); row.Children.Add(slider); to.Children.Add(row);
        slider.ValueChanged += (s, e) => { number.Text = slider.Value.ToString(format); Update(); }; return slider;
    }
    private void Range(string label, TextBox from, TextBox to)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 5) }; var ends = new StackPanel { Orientation = Orientation.Horizontal }; ends.Children.Add(from); ends.Children.Add(new TextBlock { Text = " to ", VerticalAlignment = VerticalAlignment.Center }); ends.Children.Add(to);
        DockPanel.SetDock(ends, Dock.Right); row.Children.Add(ends); row.Children.Add(new TextBlock { Text = label, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Foreground = Ink, TextWrapping = TextWrapping.Wrap }); _guidePanel.Children.Add(row);
    }
    private static BitmapSource Smaller(BitmapSource full)
    {
        double s = Math.Min(1, 1400d / Math.Max(full.PixelWidth, full.PixelHeight));
        var copy = new CachedBitmap(new TransformedBitmap(full, new ScaleTransform(s, s)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad); copy.Freeze(); return copy;
    }

    private (int W, int H) Pixels => ((int)Math.Round(PhotoW * Scale), (int)Math.Round(PhotoH * Scale));
    private void Update()
    {
        if (_loading) return;
        Item.Zoom = _zoom.Value; Item.CropX = _cx.Value; Item.CropY = _cy.Value; Item.FitMode = _fit.IsChecked == true;
        Item.Adjust = Item.Adjust with { Exposure = Math.Round(_exposure.Value, 2), Brightness = Math.Round(_brightness.Value), Contrast = Math.Round(_contrast.Value), Saturation = Math.Round(_saturation.Value) };
        _rotate.Content = $"Rotate 90° · now {Item.Rotation}°"; _levels.Content = Item.Adjust.HasLevels ? "Auto levels: on" : "Auto levels";
        _photo.Width = PhotoW * Scale; _photo.Height = PhotoH * Scale; var (w, h) = Pixels;
        if (_source is not null) _preview.Source = ImagePipeline.Finish(Item, ImagePipeline.RenderCrop(Item, _source, w, h), w, h);
        Guides();
    }
    private void AutoLevels()
    {
        if (_source is null) return; var (w, h) = Pixels;
        var (black, white) = Item.Adjust.HasLevels ? (0, 255) : PhotoAdjust.AutoLevels(ImagePipeline.RenderCrop(Item, _source, w, h));
        bool off = Item.Adjust.HasLevels; Item.Adjust = Item.Adjust with { BlackPoint = black, WhitePoint = white }; Update();
        if (!off && !Item.Adjust.HasLevels) _levels.Content = "Auto levels: not needed";
    }
    private void ResetAdjust()
    {
        _loading = true; _exposure.Value = _brightness.Value = _contrast.Value = _saturation.Value = 0; _loading = false; Item.Adjust = new(); Update();
    }
    private void Apply()
    {
        if (_guide.IsValid) _store?.SaveIdGuide(_w, _h, _guide);
        DialogResult = true;
    }

    private void GuideFields()
    {
        _loading = true; string Mm(double percent) => (percent / 100 * PhotoH).ToString("0.#");
        _headMin.Text = Mm(_guide.HeadMin); _headMax.Text = Mm(_guide.HeadMax); _eyeMin.Text = Mm(_guide.EyeMin); _eyeMax.Text = Mm(_guide.EyeMax); _show.IsChecked = _guide.Show; _loading = false;
    }
    private void ReadGuide()
    {
        if (_loading) return; var v = new double[4]; var boxes = new[] { _headMin, _headMax, _eyeMin, _eyeMax };
        for (int i = 0; i < 4; i++) if (!double.TryParse(boxes[i].Text, NumberStyles.Float, null, out v[i])) { Hint("Enter the four guide sizes in millimetres.", false); return; }
        var next = new IdGuide(v[0] / PhotoH * 100, v[1] / PhotoH * 100, v[2] / PhotoH * 100, v[3] / PhotoH * 100, _guide.Show);
        if (!next.IsValid) { Hint($"Each range needs a smaller number first, up to {PhotoH:0.#} mm.", false); return; }
        _guide = next; if (!_placed) _lines = next.Start(PhotoH); Guides();
    }
    private void MoveLine(string which, double at)
    {
        const double apart = 1; _placed = true;
        _lines = which switch
        {
            "Top" => _lines with { Top = Math.Clamp(at, _lines.Eyes + apart, PhotoH) },
            "Chin" => _lines with { Chin = Math.Clamp(at, 0, _lines.Eyes - apart) },
            _ => _lines with { Eyes = Math.Clamp(at, _lines.Chin + apart, _lines.Top - apart) }
        };
        Guides();
    }
    private void Hint(string text, bool good) { _hint.Text = text; _hint.Foreground = good ? new SolidColorBrush(Color.FromRgb(40, 100, 68)) : Brushes.Firebrick; }
    private void Guides()
    {
        _guides.Children.Clear(); _guidePanel.IsEnabled = _guide.Show; _guides.IsHitTestVisible = _guide.Show; if (_source is null) return; if (!_guide.Show) { _hint.Text = ""; return; }
        double w = PhotoW * Scale, h = PhotoH * Scale; double Y(double mm) => h - mm * Scale;
        // Shaded bands show where the eyes may sit, and where the chin may land for the current top-of-head line.
        Band(_guide.EyeMax / 100 * PhotoH, _guide.EyeMin / 100 * PhotoH, Color.FromArgb(70, 40, 130, 220)); Band(_lines.Top - _guide.HeadMin / 100 * PhotoH, _lines.Top - _guide.HeadMax / 100 * PhotoH, Color.FromArgb(70, 40, 160, 90));
        _guides.Children.Add(new Line { X1 = w / 2, X2 = w / 2, Y1 = 0, Y2 = h, Stroke = Brushes.White, StrokeThickness = 1, StrokeDashArray = [4, 4], IsHitTestVisible = false });
        Mark("Top", "Top of head", _lines.Top, Brushes.LimeGreen); Mark("Eyes", "Eyes", _lines.Eyes, Brushes.DeepSkyBlue); Mark("Chin", "Chin", _lines.Chin, Brushes.LimeGreen);
        if (_placed) { var (ok, text) = _guide.Check(_lines, PhotoH); Hint(text, ok); }
        else { Hint("Zoom and move the photo so the face meets the lines, or drag the lines onto the face to check its size.", true); _hint.Foreground = Ink; }
        void Band(double from, double to, Color colour)
        { var r = new Rectangle { Width = w, Height = Math.Max(0, (from - to) * Scale), Fill = new SolidColorBrush(colour), IsHitTestVisible = false }; Canvas.SetTop(r, Y(from)); _guides.Children.Add(r); }
        void Mark(string id, string name, double at, Brush colour)
        {
            _guides.Children.Add(new Line { X1 = 0, X2 = w, Y1 = Y(at), Y2 = Y(at), Stroke = colour, StrokeThickness = 2, IsHitTestVisible = false });
            var label = new TextBlock { Text = name, FontSize = 11, Padding = new Thickness(4, 1, 4, 1), Background = new SolidColorBrush(Color.FromArgb(170, 0, 0, 0)), Foreground = Brushes.White, IsHitTestVisible = false }; Canvas.SetTop(label, Math.Min(Y(at) + 2, h - 18)); _guides.Children.Add(label);
            var grip = new Rectangle { Width = w, Height = 14, Fill = Brushes.Transparent, Cursor = Cursors.SizeNS }; Canvas.SetTop(grip, Y(at) - 7);
            grip.MouseLeftButtonDown += (s, e) => { _drag = id; _guides.CaptureMouse(); e.Handled = true; }; _guides.Children.Add(grip);
        }
    }
}
