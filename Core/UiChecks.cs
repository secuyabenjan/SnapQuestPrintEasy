using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SnapQuestPhotoPrint.Core;

/// <summary>Drives the real windows with a throwaway database and saves pictures of them. Never opens the shop's own data or prints.</summary>
public static class UiChecks
{
    public static List<GeometryCheck> Run(string output, string basePath)
    {
        var checks = new List<GeometryCheck>(); var db = Path.Combine(Path.GetTempPath(), $"snapquest-ui-{Guid.NewGuid():N}.db"); var store = new LocalStore(db);
        try { PrinterDriver.SetOptions("Test printer", PrintSettingsChecks.FakeDriver()); Profiles(checks, store, output, basePath); Settings(checks, output, basePath); Quick(checks, output, basePath); Templates(checks, store, output, basePath); Crop(checks, store, output, basePath); }
        catch (Exception ex) { checks.Add(new("Screen workflow", false, ex.ToString())); }
        finally { foreach (Window w in Application.Current.Windows.Cast<Window>().ToList()) w.Close(); store.Dispose(); foreach (var f in new[] { db, db + "-wal", db + "-shm" }) try { File.Delete(f); } catch { } }
        return checks;
    }

    private static void Profiles(List<GeometryCheck> checks, LocalStore store, string output, string basePath)
    {
        var job = new PrintJob(); var w = new ProfilesWindow(store, [new("A4", 210, 297)], ["Test printer"], "Test printer", job, null);
        Open(w); Picture(w, output, "ui-profile-new.png");
        Press(w, "Save profile"); Press(w, "Save measurements"); bool blank = store.ListProfiles().Single().State == ProfileState.Unverified;
        Fill(w, 99, 101, 11, 9); Press(w, "Save measurements"); var one = store.ListProfiles().Single(); Picture(w, output, "ui-profile-step2.png");
        bool first = one.State == ProfileState.FirstProofMeasured && Field<TextBox>(w, "_h").Text == "";
        Fill(w, 100.1, 99.9, 10.2, 10); Press(w, "Save measurements"); var two = store.ListProfiles().Single(); Picture(w, output, "ui-profile-verified.png");
        checks.Add(new("Calibration screen: two proofs to verified", blank && first && two.State == ProfileState.Verified && two.ScaleXPercent == one.ScaleXPercent, $"{two.State}, {two.CorrectionText}"));
        w.Close();

        var main = new MainWindow(store); Open(main);
        var printers = Field<ComboBox>(main, "PrinterBox"); printers.ItemsSource = new List<string> { "(Choose printer)", "Test printer", "Other printer" };
        var profile = Field<ComboBox>(main, "ProfileBox"); var info = Field<TextBlock>(main, "PrinterInfoText"); var pdf = Field<CheckBox>(main, "PdfCorrectionCheck");
        Call(main, "AddPaths", (object)new[] { Path.Combine(basePath, "sample-portrait.jpg"), Path.Combine(basePath, "sample-landscape.jpg") });
        printers.SelectedItem = "Test printer"; profile.SelectedIndex = 1; bool on = info.Text.Contains("verified") && pdf.IsEnabled && pdf.IsChecked == false; Picture(main, output, "ui-main-profile.png");
        printers.SelectedItem = "Other printer"; bool none = profile.SelectedIndex == 0 && !pdf.IsEnabled;
        printers.SelectedItem = "Test printer"; bool back = (profile.SelectedItem as PrinterProfile)?.Id == two.Id;
        Field<ComboBox>(main, "OrientationBox").SelectedIndex = 1; bool warned = info.Text.Contains("not this sheet") && !pdf.IsEnabled;
        Field<ComboBox>(main, "OrientationBox").SelectedIndex = 0;
        checks.Add(new("Main screen: profile remembered per printer and checked", on && none && back && warned, "Switching printer restores its profile; wrong orientation warns"));
        main.UpdateLayout(); var row = Visuals(main).OfType<ComboBox>().First(c => c.Tag is PhotoItem); var item = (PhotoItem)row.Tag; bool shown = (row.SelectedItem as SizePreset)?.Name == item.PresetName;
        row.IsDropDownOpen = true; row.SelectedIndex = 0; row.IsDropDownOpen = false;
        checks.Add(new("Main screen: each photo keeps its own size", shown && item.FinishedWidthMm == 101.6 && Field<PrintJob>(main, "_job").Items[1].FinishedWidthMm == 50.8, $"First photo {item.PresetName}, second unchanged"));
    }

    // A separate database, so these profiles do not affect the other checks.
    private static void WithStore(Action<LocalStore> act)
    {
        var db = Path.Combine(Path.GetTempPath(), $"snapquest-ui-{Guid.NewGuid():N}.db"); var store = new LocalStore(db);
        try { act(store); } finally { store.Dispose(); foreach (var f in new[] { db, db + "-wal", db + "-shm" }) try { File.Delete(f); } catch { } }
    }
    private static void Settings(List<GeometryCheck> checks, string output, string basePath) => WithStore(store =>
    {
        List<PaperPreset> papers = [new("A4", 210, 297), new("4 × 6 in stock", 101.6, 152.4)]; var w = new ProfilesWindow(store, papers, ["Test printer"], "Test printer", new PrintJob(), null); Open(w);
        ComboBox List(string name) => Field<Dictionary<string, ComboBox>>(w, "_lists").Single(l => l.Key.EndsWith("}" + name)).Value;
        bool listed = Field<Dictionary<string, ComboBox>>(w, "_lists").Count == 4 && List("PageMediaType").Items.Count == 3;
        Field<ComboBox>(w, "_paperBox").SelectedIndex = 1; List("PageMediaType").SelectedIndex = 2; List("PageOutputQuality").SelectedIndex = 2; var edge = Field<CheckBox>(w, "_borderless"); edge.IsChecked = true; Click(edge);
        bool named = Field<TextBox>(w, "_name").Text == "4 × 6 in stock · Premium Glossy · Borderless · Test printer"; Press(w, "Save profile"); Picture(w, output, "ui-profile-settings.png");
        var saved = store.ListProfiles().Single(); bool kept = saved.SettingsText == "Premium Glossy · Best · Borderless" && saved.Settings.Choices.Count == 3 && saved.Borderless;
        Press(w, "＋ New profile"); bool fresh = List("PageMediaType").SelectedIndex == 0 && edge.IsChecked == false; Field<ListBox>(w, "_list").SelectedIndex = 0; bool again = List("PageMediaType").SelectedIndex == 2 && List("PageOutputQuality").SelectedIndex == 2 && edge.IsChecked == true; w.Close();

        var main = new MainWindow(store); Open(main); var printers = Field<ComboBox>(main, "PrinterBox"); printers.ItemsSource = new List<string> { "(Choose printer)", "Test printer" }; printers.SelectedItem = "Test printer"; PrintJob Job() => Field<PrintJob>(main, "_job");
        var profile = Field<ComboBox>(main, "ProfileBox"); profile.SelectedIndex = 1; bool paper = Job() is { PaperWidthMm: 101.6, PaperHeightMm: 152.4 } && Field<ComboBox>(main, "PaperBox").SelectedItem is PaperPreset { WidthMm: 101.6 };
        Call(main, "AddPaths", (object)new[] { Path.Combine(basePath, "sample-portrait.jpg"), Path.Combine(basePath, "sample-landscape.jpg") }); Press(main, "4R"); var layout = Field<LayoutResult>(main, "_layout");
        bool full = layout is { FullSheet: true, PageCount: 2 } && Field<TextBlock>(main, "SettingsText").Text == "Premium Glossy · Best · Borderless" && !Field<TextBlock>(main, "WarningsText").Text.Contains("edges may stay white"); Picture(main, output, "ui-main-4r.png");
        bool[] steps = [listed, named, kept, fresh, again, paper, full]; checks.Add(new("Printer settings: choose, save, reopen and use", steps.All(s => s), "Steps: " + string.Join(" ", steps.Select(s => s ? "ok" : "FAILED"))));

        var ask = new PrintWindow(Job(), 2, 1, new("Test printer", "<x/>", ["The printer did not accept “Best”."]), saved, []); bool all = false, one = false, told = false;
        Dialog(ask, () => { all = ask.Sheets.SequenceEqual([0, 1]); Field<RadioButton>(ask, "_one").IsChecked = true; one = ask.Sheets.SequenceEqual([1]) && Field<Button>(ask, "_print").Content as string == "Print 1 sheet"; told = Field<TextBlock>(ask, "_check").Text.Contains("did not accept") && Field<TextBlock>(ask, "_settings").Text == saved.SettingsText; Picture(ask, output, "ui-print.png"); });
        checks.Add(new("Print window: one page or all, and refused settings", all && one && told, "Shows sheets, printer, settings and anything to check")); main.Close();
    });

    private static void Quick(List<GeometryCheck> checks, string output, string basePath) => WithStore(store =>
    {
        var folder = Path.Combine(output, "ui-folder"); Directory.CreateDirectory(Path.Combine(folder, "more")); File.Copy(Path.Combine(basePath, "sample-portrait.jpg"), Path.Combine(folder, "a.jpg"), true); File.Copy(Path.Combine(basePath, "sample-landscape.jpg"), Path.Combine(folder, "more", "b.jpg"), true); File.WriteAllText(Path.Combine(folder, "notes.txt"), "x");
        var main = new MainWindow(store); Open(main); Picture(main, output, "ui-main-empty.png"); PrintJob Job() => Field<PrintJob>(main, "_job"); LayoutResult Layout() => Field<LayoutResult>(main, "_layout"); var list = Field<ListBox>(main, "ItemsList"); var page = Field<TextBlock>(main, "PageText");
        bool Key(Key key, bool ctrl = false) => (bool)typeof(MainWindow).GetMethod("Shortcut", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(main, [key, ctrl, false, false])!;
        Call(main, "AddPaths", (object)new[] { folder }); bool added = Job().Items.Select(i => i.Name).SequenceEqual(["a.jpg", "b.jpg"]);
        Press(main, "2 × 2"); Field<TextBox>(main, "AllCopiesBox").Text = "30"; bool copies = Job().Items.All(i => i.Quantity == 30) && Layout().PageCount == 5;

        bool start = page.Text == "Page 1 of 5" && !Field<Button>(main, "PrevButton").IsEnabled; Press(main, "Next ▶"); bool next = page.Text == "Page 2 of 5"; Key(System.Windows.Input.Key.PageDown); bool key = page.Text == "Page 3 of 5"; Picture(main, output, "ui-main-pages.png");
        var strip = Field<ListBox>(main, "SheetStrip"); bool drawn = strip.Items.Count == 5 && strip.Items.Cast<SheetThumb>().All(t => t.Image is not null) && strip.SelectedIndex == 2; strip.SelectedIndex = 4; bool jump = page.Text == "Page 5 of 5" && !Field<Button>(main, "NextButton").IsEnabled && Field<Canvas>(main, "PreviewCanvas").Children.OfType<Image>().Count() == Layout().Placements.Count(p => p.Page == 4);
        Key(System.Windows.Input.Key.PageUp); Press(main, "◀ Previous"); bool back = page.Text == "Page 3 of 5"; Key(System.Windows.Input.Key.PageDown); Key(System.Windows.Input.Key.PageDown); Field<TextBox>(main, "AllCopiesBox").Text = "1"; bool clamp = page.Text == "Page 1 of 1" && !strip.IsVisible;
        bool[] pages = [start, next, key, drawn, jump, back, clamp]; checks.Add(new("Review sheet: move between pages", pages.All(s => s), "Buttons, small pages and Page Up / Down; steps: " + string.Join(" ", pages.Select(s => s ? "ok" : "FAILED"))));

        list.SelectedItems.Add(Job().Items[0]); Press(main, "Passport"); bool part = Job().Items[0].FinishedWidthMm == 35 && Job().Items[1].FinishedWidthMm == 50.8; Click(Visuals(main).OfType<Button>().Where(b => b.Tag == Job().Items[1] && b.Content as string == "＋").Single());
        bool plus = Job().Items[1].Quantity == 2 && Job().Items[0].Quantity == 1 && Visuals(main).OfType<TextBox>().Single(b => b.Tag == Job().Items[1]).Text == "2"; Picture(main, output, "ui-main-ticked.png");
        Field<Expander>(main, "MoreBox").IsExpanded = true; main.Width = 1200; main.Height = 700; Picture(main, output, "ui-main-small.png"); Field<Expander>(main, "MoreBox").IsExpanded = false; main.Width = 1500; main.Height = 900; main.UpdateLayout();
        int before = Layout().TotalCopies; Press(main, "Fill the sheet"); bool fill = Layout().PageCount == 1 && Layout().TotalCopies > before && Job().Items[1].Quantity == 2; Job().Items[0].Quantity++; fill &= LayoutEngine.Pack(Job()).PageCount == 2; Job().Items[0].Quantity--;
        Press(main, "Remove ticked"); bool removed = Job().Items.Single().Name == "b.jpg"; Key(System.Windows.Input.Key.Z, true); bool undone = Job().Items.Count == 2 && Job().Items[0].FinishedWidthMm == 35;
        Key(System.Windows.Input.Key.N, true); bool cleared = Job().Items.Count == 0 && Job().PaperName == "A4" && Field<TextBlock>(main, "EmptyHint").IsVisible; Press(main, "↶ Undo"); bool returned = Job().Items.Count == 2;
        bool[] steps = [added, copies, part, plus, fill, removed, undone, cleared, returned]; checks.Add(new("Quick steps: folder, sizes, copies, fill, remove, new job", steps.All(s => s), "Steps: " + string.Join(" ", steps.Select(s => s ? "ok" : "FAILED"))));

        // Goes as far as the summary with this PC's own printer, then cancels. Nothing is sent.
        if (Field<ComboBox>(main, "PrinterBox").SelectedIndex > 0)
        {
            string summary = ""; var wait = new System.Windows.Threading.DispatcherFrame(); var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) }; var limit = System.Diagnostics.Stopwatch.StartNew();
            timer.Tick += (s, e) => { if (Application.Current.Windows.OfType<PrintWindow>().FirstOrDefault(x => x.IsLoaded) is PrintWindow ask) { if (summary == "") { summary = Field<TextBlock>(ask, "_to").Text; Picture(ask, output, "ui-print-real.png"); } ask.Close(); } if (Field<TextBlock>(main, "MessageText").Text == "Nothing was printed." || limit.ElapsedMilliseconds > 30000) { timer.Stop(); wait.Continue = false; } };
            timer.Start(); Click(Field<Button>(main, "PrintButton")); System.Windows.Threading.Dispatcher.PushFrame(wait);
            checks.Add(new("Print button reaches one summary, cancel prints nothing", summary.StartsWith("1 sheet on ") && Field<TextBlock>(main, "MessageText").Text == "Nothing was printed." && ((UIElement)main.Content).IsEnabled, summary));
        }

        // Phone-size photos: the first load may take a moment, changes afterwards must feel instant.
        var big = new List<string>(); var random = new Random(1); for (int n = 0; n < 12; n++) { var path = Path.Combine(folder, $"big{n}.jpg"); if (!File.Exists(path)) { var pixels = new byte[4000 * 3000 * 3]; for (int i = 0; i < pixels.Length; i++) pixels[i] = (byte)((i / 3 % 4000 / 16 + i / 12000 / 12 + random.Next(12)) & 255); var jpg = new JpegBitmapEncoder { QualityLevel = 90 }; jpg.Frames.Add(BitmapFrame.Create(BitmapSource.Create(4000, 3000, 96, 96, PixelFormats.Bgr24, null, pixels, 12000))); using var file = File.Create(path); jpg.Save(file); } big.Add(path); }
        Key(System.Windows.Input.Key.N, true); var watch = System.Diagnostics.Stopwatch.StartNew(); Call(main, "AddPaths", (object)big.ToArray()); long load = watch.ElapsedMilliseconds; Field<TextBox>(main, "AllCopiesBox").Text = "9"; main.UpdateLayout(); watch.Restart(); Field<TextBox>(main, "AllCopiesBox").Text = "8"; main.UpdateLayout(); long change = watch.ElapsedMilliseconds;
        checks.Add(new("Twelve 12-megapixel photos stay quick", load < 8000 && change < 500 && Job().Items.Count == 12, $"added in {load} ms, changing copies takes {change} ms")); main.Close(); Directory.Delete(folder, true);
    });

    private static void Templates(List<GeometryCheck> checks, LocalStore store, string output, string basePath)
    {
        List<PaperPreset> papers = [new("A4", 210, 297), new("4 × 6 in stock", 101.6, 152.4)]; List<SizePreset> sizes = [new("ID · 35 × 45 mm", 35, 45), new("ID · 2 × 2 in", 50.8, 50.8)];
        var w = new TemplatesWindow(store, papers, sizes, null); Open(w); SheetTemplate Now() => Field<SheetTemplate>(w, "_t"); string Status() => Field<TextBlock>(w, "_status").Text;
        bool examples = Now().Slots.Count == 6; Press(w, "＋ New template"); Field<TextBox>(w, "_name").Text = "Test sheet"; Press(w, "Save"); bool refused = Status().Contains("at least one");
        Field<ComboBox>(w, "_size").SelectedIndex = 0; Press(w, "Add one slot"); Press(w, "Add one slot"); Press(w, "Duplicate slot"); bool clear = Now().Validate().Count == 0 && Now().Slots.Count == 3;
        Call(w, "Move", 60.3, 100.2, "drag"); bool moved = (Now().Slots[2].X, Now().Slots[2].Y) == (60.5, 100);
        var canvas = Field<Canvas>(w, "_canvas"); canvas.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w)!, 0, Key.Right) { RoutedEvent = Keyboard.PreviewKeyDownEvent }); bool nudged = Now().Slots[2].X == 61;
        Field<TextBox>(w, "_x").Text = "5"; Field<TextBox>(w, "_y").Text = "5"; Press(w, "Save"); bool overlap = Status().Contains("overlap") && store.ListTemplates().All(t => t.Name != "Test sheet"); Picture(w, output, "ui-template-error.png");
        Press(w, "Undo"); Press(w, "Undo"); bool undone = (Now().Slots[2].X, Now().Slots[2].Y) == (61, 100);
        Press(w, "Delete slot"); bool deleted = Now().Slots.Count == 2; Press(w, "Fill sheet (replaces all slots)"); Field<TextBox>(w, "_name").Text = "Passport sheet"; Press(w, "Save"); Picture(w, output, "ui-template-editor.png");
        bool saved = store.ListTemplates().Single(t => t.Name == "Passport sheet").Slots.Count == 20; Press(w, "Duplicate"); bool copied = store.ListTemplates().Any(t => t.Name == "Passport sheet (copy)"); bool chosen = Now().Name == "Passport sheet (copy)";
        Press(w, "＋ New template"); Field<CheckBox>(w, "_shared").IsChecked = true; Click(Field<CheckBox>(w, "_shared")); Press(w, "Fill sheet (replaces all slots)"); Picture(w, output, "ui-template-shared.png"); bool shared = Now().SharedCutLines && Now().LinesUp && Now().Validate().Count == 0 && Field<TextBox>(w, "_gap").Text == "0";
        Field<TextBox>(w, "_name").Text = "Touching sheet"; Press(w, "Save"); Press(w, "Save and use"); chosen &= w.Chosen?.Name == "Touching sheet" && !w.IsVisible;
        bool[] steps = [shared, examples, refused, clear, moved, nudged, overlap, undone, deleted, saved, copied, chosen];
        checks.Add(new("Template editor: build, fix, save and reuse a sheet", steps.All(s => s), "Steps: " + string.Join(" ", steps.Select(s => s ? "ok" : "FAILED"))));

        var main = new MainWindow(store); Open(main); Call(main, "AddPaths", (object)new[] { Path.Combine(basePath, "sample-portrait.jpg"), Path.Combine(basePath, "sample-landscape.jpg") });
        var layout = Field<ComboBox>(main, "LayoutBox"); PrintJob Job() => Field<PrintJob>(main, "_job"); foreach (var i in Job().Items) i.Quantity = 5; Call(main, "RefreshItems");
        layout.SelectedItem = layout.Items.OfType<SheetTemplate>().Single(t => t.Slots.Count == 8); var placed = Field<LayoutResult>(main, "_layout");
        bool used = placed.PageCount == 2 && placed.Placements[0].Width == 90 && !Field<ComboBox>(main, "PaperBox").IsEnabled && Job().PaperName == "A4"; Picture(main, output, "ui-main-template.png");
        var paper = Field<ComboBox>(main, "PaperBox"); var sheet = paper.SelectedItem; paper.SelectedIndex = 2; used &= Job().PaperWidthMm == 210; paper.SelectedItem = sheet;
        layout.SelectedIndex = 0; bool back = Job().Template is null && Field<ComboBox>(main, "PaperBox").IsEnabled && Field<LayoutResult>(main, "_layout").Placements[0].Width == 50.8;
        Press(main, "↶ Undo"); bool undo = Job().Template?.Slots.Count == 8 && (layout.SelectedItem as SheetTemplate)?.Slots.Count == 8;
        checks.Add(new("Main screen: switch between auto arrange and a template", used && back && undo, "Sheet follows the template; undo restores it"));
        layout.SelectedIndex = 0; var tick = Field<CheckBox>(main, "SharedCheck"); foreach (var i in Job().Items) { i.FinishedWidthMm = 50.8; i.FinishedHeightMm = 50.8; }
        tick.IsChecked = true; var lines = Field<LayoutResult>(main, "_layout"); bool on = Job() is { SharedCutLines: true, GapMm: 0 } && lines.CutLines.Count > 0 && !lines.CornerMarks; Picture(main, output, "ui-main-shared.png");
        tick.IsChecked = false; lines = Field<LayoutResult>(main, "_layout"); checks.Add(new("Main screen: shared cut lines on and off", on && Job() is { SharedCutLines: false, GapMm: 9 } && lines.CornerMarks && lines.CutLines.Count == 0, "Gap becomes 0 for touching photos and returns to 9 mm"));
    }

    private static void Crop(List<GeometryCheck> checks, LocalStore store, string output, string basePath)
    {
        var photo = Path.Combine(basePath, "sample-portrait.jpg"); var im = ImagePipeline.Decode(photo); var cache = Path.Combine(output, "crop-cache");
        var item = new PhotoItem { SourcePath = photo, PixelWidth = im.PixelWidth, PixelHeight = im.PixelHeight, FinishedWidthMm = 35, FinishedHeightMm = 45 }; var job = new PrintJob { Items = [item] };
        byte[] Pdf() { var path = Path.Combine(output, "guide-proof.pdf"); PdfExporter.Write(job, LayoutEngine.Pack(job), path, cache); return File.ReadAllBytes(path); }
        var before = Pdf(); var w = new CropWindow(item, 0, 0, store); bool shown = false, hint = false, reset = false, size = false;
        bool? result = Dialog(w, () =>
        {
            var guides = Field<Canvas>(w, "_guides"); shown = guides.Children.Count > 5; Picture(w, output, "ui-crop-guides.png");
            Call(w, "MoveLine", "Chin", 20d); hint = Field<TextBlock>(w, "_hint").Text.Contains("Zoom in"); Field<TextBox>(w, "_headMin").Text = "20"; hint &= Field<TextBlock>(w, "_hint").Text.Contains("allowed 20–36");
            Field<Slider>(w, "_exposure").Value = .5; Field<Slider>(w, "_contrast").Value = 20; Press(w, "Auto levels"); Picture(w, output, "ui-crop-adjust.png");
            Press(w, "Reset light and colour"); reset = w.Item.Adjust.IsNone; Press(w, "Rotate 90° · now 0°"); size = Field<Grid>(w, "_photo") is var g && g.Width > g.Height; w.Item.Rotation = 0; Press(w, "Apply");
        });
        bool saved = Math.Abs(store.GetIdGuide(35, 45).HeadMin * .45 - 20) < .001; job.Items = [w.Item]; w.Item.Id = item.Id; bool clean = before.SequenceEqual(Pdf());
        bool[] steps = [result == true, shown, hint, reset, size, saved]; checks.Add(new("Crop screen: adjust, reset, rotate and ID guides", steps.All(s => s), "Steps: " + string.Join(" ", steps.Select(s => s ? "ok" : "FAILED"))));
        checks.Add(new("ID guides never reach the output", clean && store.GetIdGuide(35, 45).Show, "PDF is identical with guides on"));
    }
    private static bool? Dialog(Window w, Action act)
    {
        w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = w.Top = -10000; w.ShowInTaskbar = false; w.ShowActivated = false; Exception? failed = null;
        w.ContentRendered += (s, e) => { try { act(); } catch (Exception ex) { failed = ex; } finally { if (w.IsVisible) w.Close(); } };
        var result = w.ShowDialog(); return failed is null ? result : throw new InvalidOperationException("Dialog step failed", failed);
    }

    private static void Open(Window w) { w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -10000; w.Top = -10000; w.ShowInTaskbar = false; w.ShowActivated = false; w.Show(); w.UpdateLayout(); }
    private static void Picture(Window w, string output, string name)
    {
        w.UpdateLayout(); w.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        var root = (FrameworkElement)w.Content; var size = new Size(root.ActualWidth + root.Margin.Left + root.Margin.Right, root.ActualHeight + root.Margin.Top + root.Margin.Bottom);
        var back = new DrawingVisual(); using (var dc = back.RenderOpen()) dc.DrawRectangle(w.Background ?? Brushes.White, null, new Rect(size));
        var bitmap = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(back); bitmap.Render(root);
        using var file = File.Create(Path.Combine(output, name)); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap)); png.Save(file);
    }
    private static T Field<T>(object owner, string name) => (T)owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(owner)!;
    private static void Call(object owner, string name, params object[] args)
    {
        if (owner.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(owner, args) is not Task work) return;
        var wait = new System.Windows.Threading.DispatcherFrame(); work.ContinueWith(_ => wait.Continue = false); if (!work.IsCompleted) System.Windows.Threading.Dispatcher.PushFrame(wait); work.GetAwaiter().GetResult();
    }
    private static IEnumerable<DependencyObject> All(DependencyObject root) => LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>().SelectMany(c => All(c).Prepend(c));
    private static IEnumerable<DependencyObject> Visuals(DependencyObject root) => Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(root)).Select(i => VisualTreeHelper.GetChild(root, i)).SelectMany(c => Visuals(c).Prepend(c));
    private static void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    private static void Press(Window w, string text) => All(w).OfType<Button>().Single(b => b.Content as string == text).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    private static void Fill(Window w, params double[] values)
    {
        var names = new[] { "_h", "_v", "_left", "_top" };
        for (int i = 0; i < 4; i++) Field<TextBox>(w, names[i]).Text = values[i].ToString();
    }
}
