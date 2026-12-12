using System.Windows.Media;

namespace SnapQuestPhotoPrint.Core;

/// <summary>Shared cut lines: positions, fallback when photos do not line up, and print and PDF output.</summary>
public static class CutLineChecks
{
    private static bool Near(double a, double b, double by = .001) => Math.Abs(a - b) < by;
    private static PhotoItem Photo(double w, double h, int copies, string path = "a.jpg") => new() { SourcePath = path, PixelWidth = 3000, PixelHeight = 3000, Quantity = copies, FinishedWidthMm = w, FinishedHeightMm = h };
    private static PrintJob Cards(int copies, string path = "a.jpg") => new() { SharedCutLines = true, GapMm = 0, Items = [Photo(90, 54, copies, path)] };

    public static List<GeometryCheck> Run()
    {
        var checks = new List<GeometryCheck>(); var job = Cards(8); var l = LayoutEngine.Pack(job);
        var down = l.CutLines.Where(c => c.X1 == c.X2).ToList(); var across = l.CutLines.Where(c => c.Y1 == c.Y2).ToList();
        bool at = down.Select(c => c.X1).Distinct().Order().Zip([5d, 95, 185]).All(z => Near(z.First, z.Second)) && across.Select(c => c.Y1).Distinct().Order().Zip([5d, 59, 113, 167, 221]).All(z => Near(z.First, z.Second));
        bool ends = down.All(c => c.Y1 == 0 && Near(c.Y2, 3.5) || Near(c.Y1, 222.5) && c.Y2 == 297) && across.All(c => c.X1 == 0 && Near(c.X2, 3.5) || Near(c.X1, 186.5) && c.X2 == 210);
        checks.Add(new("Shared cut lines: 2 × 4 card grid", l.Errors.Count == 0 && !l.CornerMarks && down.Count == 6 && across.Count == 10 && at && ends, "3 cuts down and 5 across, two ends each = 16 lines, paper edge to 1.5 mm from the photos"));
        l = LayoutEngine.Pack(Cards(13)); checks.Add(new("Shared cut lines on every sheet", l.PageCount == 2 && l.CutLines.Count(c => c.Page == 0) == 18 && l.CutLines.Count(c => c.Page == 1) == 12, "10 cards then 3; the part-filled sheet still lines up"));

        PrintJob Mixed(double gap) => new() { SharedCutLines = true, GapMm = gap, Items = [Photo(90, 54, 2), Photo(50.8, 50.8, 3)] };
        var tight = LayoutEngine.Pack(Mixed(0)); var roomy = LayoutEngine.Pack(Mixed(9));
        checks.Add(new("Uneven sheets fall back safely", tight.CutLines.Count + roomy.CutLines.Count == 0 && !tight.CornerMarks && roomy.CornerMarks && tight.Warnings[0].Contains("No cut marks") && roomy.Warnings[0].Contains("Corner marks will print"), "Corner marks when there is room, otherwise none, always with a note"));
        job.MarginMm = 4; var narrow = LayoutEngine.Pack(job); job = Cards(8); job.SharedCutLines = false; bool corner = LayoutEngine.Pack(job).Errors.Count > 0; job.GapMm = 9; var plain = LayoutEngine.Pack(job); job.CutMarks = false; job.SharedCutLines = true; var off = LayoutEngine.Pack(job);
        checks.Add(new("Cut mark rules and off switch", narrow.Errors.Count > 0 && corner && plain is { CornerMarks: true, CutLines.Count: 0 } && off is { CornerMarks: false, CutLines.Count: 0 }, "Shared lines need a 4.5 mm margin; corner marks still need a 9 mm gap"));

        var sheet = new SheetTemplate { SharedCutLines = true, Slots = SheetTemplate.Grid(210, 297, 35, 45, 0, 4.5) }; bool valid = sheet.Validate().Count == 0 && sheet.LinesUp; job = new PrintJob { Items = [Photo(10, 10, 30)] }; job.UseTemplate(sheet); l = LayoutEngine.Pack(job);
        sheet.Slots[7].X += 1; sheet.Slots.RemoveAt(8); sheet.Slots.RemoveAt(6);
        checks.Add(new("Shared cut lines in templates", valid && sheet.Validate().Count == 0 && !sheet.LinesUp && l.PageCount == 1 && l.CutLines.Count == 2 * (6 + 7) && !l.CornerMarks, "5 × 6 touching slots give 13 cuts; a slot moved 1 mm is noticed"));
        return checks;
    }

    public static IEnumerable<GeometryCheck> Output(string photo, string output, string cache)
    {
        var job = Cards(8, photo); var l = LayoutEngine.Pack(job); var path = Path.Combine(output, "shared-cut-lines-proof.pdf"); PdfExporter.Write(job, l, path, cache);
        var text = System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(path)); var first = l.CutLines[0]; double u = 96 / 25.4, pt = 72 / 25.4; string N(double v) => v.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
        bool pdf = text.Split("0.35 w 0 G ").Length - 1 == 16 && text.Contains($"{N(first.X1 * pt)} {N(297 * pt)} m {N(first.X2 * pt)} {N((297 - first.Y2) * pt)} l S");
        var lines = MainWindow.BuildPrintPages(job, l, cache).Single().Drawing.Children.OfType<GeometryDrawing>().Select(d => d.Geometry).OfType<LineGeometry>().ToList();
        bool print = lines.Count == 16 && lines.Zip(l.CutLines).All(z => Near(z.First.StartPoint.X, z.Second.X1 * u) && Near(z.First.StartPoint.Y, z.Second.Y1 * u) && Near(z.First.EndPoint.X, z.Second.X2 * u) && Near(z.First.EndPoint.Y, z.Second.Y2 * u));
        yield return new("Shared cut lines match in PDF and print", pdf && print, "16 vector lines at the same positions, no corner marks");
    }
}
