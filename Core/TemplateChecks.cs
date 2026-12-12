using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SnapQuestPhotoPrint.Core;

/// <summary>Fixed layouts: exact positions, validation, editor helpers, storage, and print and PDF output.</summary>
public static class TemplateChecks
{
    private static bool Near(double a, double b, double by = .001) => Math.Abs(a - b) < by;
    private static TemplateSlot At(double x, double y, double w, double h) => new() { X = x, Y = y, Width = w, Height = h };

    public static List<GeometryCheck> Run()
    {
        var checks = new List<GeometryCheck>(); var examples = SheetTemplate.Examples(); var id = examples[0]; var cards = examples[1];
        checks.Add(new("Example templates are valid", id.Validate().Count == 0 && cards.Validate().Count == 0 && id.Slots.Count == 6 && cards.Slots.Count == 8 && id.NeedsBorderless && !cards.NeedsBorderless, "6 ID photos on 4 × 6 in; 8 calling cards on A4"));

        var job = new PrintJob { Items = [new() { SourcePath = "a.jpg", PixelWidth = 3000, PixelHeight = 3000, Quantity = 5, FinishedWidthMm = 10, FinishedHeightMm = 10 }, new() { SourcePath = "b.jpg", PixelWidth = 3000, PixelHeight = 3000, Quantity = 6 }] };
        job.UseTemplate(cards); var l = LayoutEngine.Pack(job);
        bool exact = l.Placements.Select((p, i) => { var s = cards.Slots[i % 8]; return p.Page == i / 8 && p.X == s.X && p.Y == s.Y && p.Width == 90 && p.Height == 54 && p.Item == job.Items[i < 5 ? 0 : 1]; }).All(ok => ok);
        checks.Add(new("Photos fill template slots in order", l.Errors.Count == 0 && l.TotalCopies == 11 && l.PageCount == 2 && exact && job.PaperWidthMm == 210, $"{l.TotalCopies} copies across {l.PageCount} sheets at exact slot positions"));
        job.UseTemplate(null); bool auto = LayoutEngine.Pack(job).Placements[0].Width == 10;
        var old = System.Text.Json.JsonSerializer.Deserialize<PrintJob>("{\"Name\":\"Old\"}")!;
        checks.Add(new("Auto arrange and older jobs unchanged", auto && old.Template is null, "Jobs saved before templates still arrange automatically"));

        SheetTemplate Sheet(bool marks, params TemplateSlot[] slots) => new() { CutMarks = marks, Slots = [.. slots] };
        bool Blocks(SheetTemplate t, string word) => t.Validate().Any(e => e.Contains(word));
        checks.Add(new("Template problems are found",
            Blocks(Sheet(false, At(10, 10, 50, 50), At(59, 10, 50, 50)), "overlap") && Sheet(false, At(10, 10, 50, 50), At(60, 10, 50, 50)).Validate().Count == 0
            && Blocks(Sheet(false, At(161, 10, 50, 50)), "off the paper") && Blocks(Sheet(false, At(-1, 10, 50, 50)), "off the paper")
            && Blocks(Sheet(true, At(4, 10, 50, 50)), "paper edge") && Blocks(Sheet(true, At(10, 10, 50, 50), At(68, 10, 50, 50)), "gap for cut marks") && Sheet(true, At(4.5, 10, 50, 50), At(63.5, 10, 50, 50)).Validate().Count == 0
            && Blocks(Sheet(false), "at least one") && Blocks(Sheet(false, At(0, 0, double.NaN, 10)), "at least 5"), "Overlap, off paper, cut-mark room, empty and bad sizes"));
        job.UseTemplate(Sheet(false, At(0, 0, 50, 50), At(40, 0, 50, 50)));
        checks.Add(new("Bad template blocks output", LayoutEngine.Pack(job) is { Errors.Count: > 0, Placements.Count: 0 }, "Nothing is placed until it is fixed"));

        var snap = Sheet(false, At(20, 30, 50, 50), At(100, 100, 40, 40)); var moving = snap.Slots[1];
        checks.Add(new("Slots snap while dragging", snap.Snap(moving, 70.9, 29.2) == (70, 30) && snap.Snap(moving, 110.3, 120.2) == (110.5, 120) && snap.Snap(moving, 400, -50) == (170, 0), "Other slots first, then a 0.5 mm grid, never off the paper"));
        var grid = SheetTemplate.Grid(210, 297, 35, 45, 9, 4.5); var full = Sheet(true); full.Slots = grid; var spot = Sheet(true, At(4.5, 4.5, 90, 54)).FreeSpot(90, 54);
        checks.Add(new("Fill sheet makes an even grid", grid.Count == 20 && full.Validate().Count == 0 && Near(grid[0].X, 210 - grid[^1].X - 35) && SheetTemplate.Grid(210, 297, 300, 10, 0, 0).Count == 0 && spot.X == 103.5 && spot.Y == 4.5, "35 × 45 mm fills 4 × 5, centred"));
        checks.Add(Store()); return checks;
    }

    private static GeometryCheck Store()
    {
        var file = Path.Combine(Path.GetTempPath(), $"snapquest-check-{Guid.NewGuid():N}.db"); const string name = "Templates are saved and examples added once";
        try
        {
            var t = new SheetTemplate { Name = "Shop's sheet", PaperName = "Odd", PaperWidthMm = 300.5, PaperHeightMm = 200, CutMarks = false, Slots = [new() { X = 1.5, Y = 2.25, Width = 35, Height = 45, Rotation = 90, Label = "Ana" }] }; var job = new PrintJob { Name = "With template" }; job.UseTemplate(t);
            using (var old = new LocalStore(file)) { old.SaveProfile(new PrinterProfile { Name = "Kept" }); old.Exec("DROP TABLE templates; PRAGMA user_version=1;"); }
            bool seeded; using (var store = new LocalStore(file)) { seeded = store.ListTemplates().Count == 2 && store.ListProfiles().Single().Name == "Kept"; foreach (var x in store.ListTemplates()) store.DeleteTemplate(x.Id); store.SaveTemplate(t); store.Save(job); store.DeleteTemplate("none"); }
            using var again = new LocalStore(file); string Json(object? o) => System.Text.Json.JsonSerializer.Serialize(o);
            bool same = Json(again.ListTemplates().Single()) == Json(t); again.DeleteTemplate(t.Id);
            return new(name, seeded && same && Json(again.Load(job.Id)?.Template) == Json(t), "Exact reload; deleted examples stay deleted; saved jobs keep their own copy");
        }
        catch (Exception ex) { return new(name, false, ex.Message); }
        finally { foreach (var f in new[] { file, file + "-wal", file + "-shm" }) try { File.Delete(f); } catch { } }
    }

    public static IEnumerable<GeometryCheck> Output(string portrait, string landscape, string output, string cache)
    {
        PhotoItem Photo(string path, int copies) { var b = ImagePipeline.Decode(path); return new() { SourcePath = path, PixelWidth = b.PixelWidth, PixelHeight = b.PixelHeight, Quantity = copies }; }
        string Pdf(PrintJob job, string file) { var path = Path.Combine(output, file); PdfExporter.Write(job, LayoutEngine.Pack(job), path, cache); return System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(path)); }
        int Count(string text, string part) => text.Split(part).Length - 1;
        var id = new PrintJob { Items = [Photo(portrait, 4), Photo(landscape, 5)] }; id.UseTemplate(SheetTemplate.Examples()[0]); var text = Pdf(id, "template-id-proof.pdf");
        yield return new("Template PDF page size and photo count", Count(text, "/MediaBox [0 0 288 432]") == 2 && Count(text, " Do Q") == 9 && Count(text, "/Subtype /Image") == 2 && Count(text, " re S Q") == 9, "9 photos on two exact 4 × 6 in pages");
        var cards = new PrintJob { Items = [Photo(landscape, 8)] }; cards.UseTemplate(SheetTemplate.Examples()[1]); text = Pdf(cards, "template-cards-proof.pdf");
        yield return new("Calling card template PDF", Count(text, "/MediaBox [0 0 595.2756 841.8898]") == 1 && Count(text, " Do Q") == 8 && Count(text, "/Subtype /Image") == 1, "8 cards on one exact A4 page");

        var mixed = new PrintJob { Items = [Photo(landscape, 3)] };
        mixed.UseTemplate(new SheetTemplate { CutMarks = false, Slots = [At(10, 10, 90, 54), At(110, 10, 54, 90), new() { X = 10, Y = 110, Width = 54, Height = 90, Rotation = 90 }] }); Pdf(mixed, "template-mixed-proof.pdf");
        var layout = LayoutEngine.Pack(mixed); const double u = 96 / 25.4; var drawn = MainWindow.BuildPrintPages(mixed, layout, cache).Single().Drawing.Children.OfType<ImageDrawing>().ToList();
        bool shape = drawn.Count == 3 && drawn.All(d => d.ImageSource is BitmapSource b && Near((double)b.PixelWidth / b.PixelHeight, d.Rect.Width / d.Rect.Height, .01));
        bool place = drawn.Zip(mixed.Template!.Slots).All(z => Near(z.First.Rect.X, z.Second.X * u) && Near(z.First.Rect.Y, z.Second.Y * u) && Near(z.First.Rect.Width, z.Second.Width * u) && Near(z.First.Rect.Height, z.Second.Height * u));
        yield return new("One photo in wide, tall and sideways slots", shape && place, "Printed at exact slot positions without stretching");
    }
}
