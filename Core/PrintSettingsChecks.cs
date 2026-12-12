using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Xps.Packaging;

namespace SnapQuestPhotoPrint.Core;

/// <summary>Saved driver settings, sheet packing for photo prints, and the sheets sent to a printer. Uses a made-up driver and an XPS file, never a real printer.</summary>
public static class PrintSettingsChecks
{
    private const string Psk = "{http://schemas.microsoft.com/windows/2003/08/printing/printschemakeywords}", Vendor = "{urn:test-printer}";
    /// <summary>A small made-up driver listing in the same format Windows drivers use.</summary>
    public static PrinterOptions FakeDriver()
    {
        static string Name(string text) => $"<psf:Property name=\"psk:DisplayName\"><psf:Value>{text}</psf:Value></psf:Property>";
        static string Feature(string name, string label, params (string Name, string Label)[] options) => $"<psf:Feature name=\"{name}\">{Name(label)}{string.Concat(options.Select(o => $"<psf:Option name=\"{o.Name}\">{Name(o.Label)}</psf:Option>"))}</psf:Feature>";
        static string Size(string name, string label, int w, int h) => $"<psf:Option name=\"{name}\">{Name(label)}<psf:ScoredProperty name=\"psk:MediaSizeWidth\"><psf:Value>{w}</psf:Value></psf:ScoredProperty><psf:ScoredProperty name=\"psk:MediaSizeHeight\"><psf:Value>{h}</psf:Value></psf:ScoredProperty></psf:Option>";
        return PrinterOptions.Parse("<psf:PrintCapabilities xmlns:psf=\"http://schemas.microsoft.com/windows/2003/08/printing/printschemaframework\" xmlns:psk=\"http://schemas.microsoft.com/windows/2003/08/printing/printschemakeywords\" xmlns:v=\"urn:test-printer\">" +
            Feature("psk:PageMediaType", "Paper Type", ("psk:Plain", "Plain paper"), ("v:Gloss", "Premium Glossy")) + Feature("psk:PageOutputQuality", "Quality", ("v:Std", "Standard"), ("v:Best", "Best")) +
            Feature("psk:PageOutputColor", "Color", ("psk:Color", "Color"), ("psk:Monochrome", "Grayscale")) + Feature("psk:PageInputBin", "Source", ("v:Rear", "Rear feeder")) + Feature("psk:PageBorderless", "Borderless", ("psk:None", "Off"), ("psk:Borderless", "On")) +
            $"<psf:Feature name=\"psk:PageMediaSize\">{Size("psk:ISOA4", "A4", 210000, 297000)}{Size("v:Photo4x6", "4 x 6 in", 101600, 152400)}</psf:Feature></psf:PrintCapabilities>");
    }

    public static List<GeometryCheck> Run()
    {
        var checks = new List<GeometryCheck>(); var driver = FakeDriver(); var shown = driver.Shown.ToList();
        bool listed = shown.Select(f => f.LocalName).SequenceEqual(["PageMediaType", "PageOutputQuality", "PageOutputColor", "PageInputBin"]) && shown[0].Options[1] is { Name: Vendor + "Gloss", Label: "Premium Glossy" };
        checks.Add(new("Printer choices come from the driver", listed, string.Join(", ", shown.Select(f => f.Label))));
        checks.Add(new("Driver paper found in either orientation", driver.Size(152.4, 101.6)?.Name == Vendor + "Photo4x6" && driver.Size(101.9, 152.1)?.Name == Vendor + "Photo4x6" && driver.Size(127, 177.8) is null, "4 × 6 in matched, 5 × 7 in not listed"));

        var s = new PrinterSettings(); s.Set(new(Psk + "PageMediaType", Psk + "Plain", "Plain paper")); s.Set(new(Psk + "PageMediaType", Vendor + "Gloss", "Premium Glossy")); s.Set(new(Psk + "PageOutputQuality", Vendor + "Best", "Best"));
        const string empty = "<psf:PrintTicket xmlns:psf=\"http://schemas.microsoft.com/windows/2003/08/printing/printschemaframework\" version=\"1\" xmlns:p=\"http://schemas.microsoft.com/windows/2003/08/printing/printschemakeywords\"><psf:Feature name=\"p:PageMediaType\"><psf:Option name=\"p:Plain\"/></psf:Feature></psf:PrintTicket>";
        var xml = PrinterDriver.Select(empty, s.Choices, driver.Size(101.6, 152.4)); var got = PrinterDriver.Selected(xml); var mm = PrinterDriver.SizeMm(xml);
        checks.Add(new("Saved choices replace the printer's defaults", got.Count == 3 && got[Psk + "PageMediaType"] == Vendor + "Gloss" && got[Psk + "PageOutputQuality"] == Vendor + "Best" && got[Psk + "PageMediaSize"] == Vendor + "Photo4x6" && mm == (101.6, 152.4), "One option per setting, with the maker's own names"));
        var sheet = new PrintJob(); sheet.SetPaper(new("4 × 6", 101.6, 152.4), true); bool fits = PrinterDriver.PaperProblem(xml, sheet) is null; sheet.SetPaper(new("A4", 210, 297), false);
        checks.Add(new("A different paper in the driver is reported", fits && PrinterDriver.PaperProblem(xml, sheet) is not null, "4 × 6 ticket with an A4 sheet warns"));

        var p = new PrinterProfile { Name = "Glossy", PrinterName = "A", Borderless = true, Settings = new() { Choices = s.Choices, DriverData = "AAEC" } }; var back = JsonSerializer.Deserialize<PrinterProfile>(JsonSerializer.Serialize(p))!;
        var old = JsonSerializer.Deserialize<PrinterProfile>("{\"Name\":\"Old\",\"PrinterName\":\"A\",\"Borderless\":false}")!;
        checks.Add(new("Print settings are saved in the profile", back.SettingsText == "Premium Glossy · Best · Borderless" && back.Settings.DriverData == "AAEC" && old.Settings.IsEmpty && old.SettingsText.Contains("default"), $"{back.SettingsText}; older profiles still open"));

        PhotoItem Photo(int w, int h, int copies) => new() { SourcePath = "x.jpg", PixelWidth = w, PixelHeight = h, Quantity = copies, FinishedWidthMm = 101.6, FinishedHeightMm = 152.4 };
        var two = new PrintJob { Items = [Photo(2000, 3000, 2)] }; var packed = LayoutEngine.Pack(two); two.AllowRotation = false; int straight = LayoutEngine.Pack(two).PageCount;
        checks.Add(new("Two 4R prints share one A4 sheet", packed.PageCount == 1 && packed.Errors.Count == 0 && packed.Placements.All(x => Math.Abs(x.Width - 152.4) < .001 && x.AutoRotated) && straight == 2, "Turned sideways: 1 sheet instead of 2"));
        var wide = new PrintJob { MatchPhotoShape = true, Items = [Photo(3000, 2000, 1)] }; var a = LayoutEngine.Pack(wide).Placements[0]; wide.MatchPhotoShape = false; var b = LayoutEngine.Pack(wide).Placements[0];
        wide.MatchPhotoShape = true; wide.Items[0].FinishedWidthMm = 35; wide.Items[0].FinishedHeightMm = 45; var id = LayoutEngine.Pack(wide).Placements[0];
        checks.Add(new("Landscape photos print landscape, ID photos do not", a is { Width: 152.4, Height: 101.6, AutoRotated: false } && b is { Width: 101.6, Height: 152.4 } && id is { Width: 35, Height: 45 } && !JsonSerializer.Deserialize<PrintJob>("{}")!.MatchPhotoShape, "Jobs saved earlier keep their old crop"));
        var full = new PrintJob { MatchPhotoShape = true, Items = [Photo(2000, 3000, 2), Photo(3000, 2000, 1)] }; full.SetPaper(new("4 × 6", 101.6, 152.4), false); var covers = LayoutEngine.Pack(full);
        full.Items[0].FinishedWidthMm = 50; bool mixed = LayoutEngine.Pack(full).FullSheet;
        checks.Add(new("4R on 4 × 6 paper covers the sheet", covers is { FullSheet: true, PageCount: 3, CornerMarks: false } && covers.Errors.Count == 0 && covers.Placements.All(x => x is { X: 0, Y: 0, Width: 101.6, Height: 152.4 }) && covers.Placements[2].AutoRotated && !mixed, "One photo per sheet, no margin or marks, landscape photo turned"));
        return checks;
    }

    public static IEnumerable<GeometryCheck> Output(string portrait, string landscape, string output, string cache)
    {
        PhotoItem Photo(string path, int copies) { var l = ImagePipeline.Load(path); return new() { SourcePath = path, PixelWidth = l.PixelWidth, PixelHeight = l.PixelHeight, Quantity = copies, FinishedWidthMm = 50.8, FinishedHeightMm = 50.8 }; }
        var job = new PrintJob { Items = [Photo(portrait, 30), Photo(landscape, 10)] }; var layout = LayoutEngine.Pack(job); var file = Path.Combine(output, "print-proof.xps"); File.Delete(file);
        using (var xps = new XpsDocument(file, FileAccess.ReadWrite)) PrintService.Write(XpsDocument.CreateXpsDocumentWriter(xps), new System.Printing.PrintTicket(), job, [0, 1, 2], cache, null);
        int pages, documents; bool size, drawn; var dot = new byte[4]; using (var xps = new XpsDocument(file, FileAccess.Read))
        {
            var all = xps.GetFixedDocumentSequence(); pages = all.DocumentPaginator.PageCount; documents = all.References.Count; var last = all.DocumentPaginator.GetPage(2); size = Math.Abs(last.Size.Width - 793.7) < .1 && Math.Abs(last.Size.Height - 1122.5) < .1;
            var picture = new RenderTargetBitmap(794, 1123, 96, 96, PixelFormats.Pbgra32); picture.Render(last.Visual); picture.CopyPixels(new(80, 80, 1, 1), dot, 4, 0); drawn = dot[0] + dot[1] + dot[2] < 750;
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(picture)); using var save = File.Create(Path.Combine(output, "print-proof.png")); png.Save(save);
        }
        yield return new("Chosen sheets go to the printer as one job", layout.PageCount == 4 && pages == 3 && documents == 1 && size && drawn, $"{pages} A4 pages in {documents} print job, checked through an XPS file{(size ? "" : "; wrong size")}{(drawn ? "" : $"; blank {string.Join(",", dot)}")}");
        var item = Photo(landscape, 1); item.Zoom = 1.3; item.CropX = .4; item.Adjust = new() { Contrast = 20 }; double worst = 0;
        foreach (bool turn in new[] { false, true })
        {
            static byte[] Small(BitmapSource s) { var b = new FormatConvertedBitmap(new TransformedBitmap(s, new ScaleTransform(24d / s.PixelWidth, 24d / s.PixelHeight)), PixelFormats.Bgr32, null, 0); var d = new byte[24 * 24 * 4]; b.CopyPixels(new(0, 0, Math.Min(24, b.PixelWidth), Math.Min(24, b.PixelHeight)), d, 96, 0); return d; }
            var print = Small(ImagePipeline.LoadFresh(ImagePipeline.RenderCropJpeg(item, 90, 54, cache, turn))); var screen = Small(ImagePipeline.PreviewCrop(item, 90, 54, turn)); worst = Math.Max(worst, print.Zip(screen, (x, y) => (double)Math.Abs(x - y)).Average());
        }
        yield return new("Fast preview matches the printed crop", worst < 4, $"average colour difference {worst:0.0} of 255");
    }
}
