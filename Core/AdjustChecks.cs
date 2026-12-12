using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SnapQuestPhotoPrint.Core;

/// <summary>Photo adjustment math and output, and the on-screen ID guides.</summary>
public static class AdjustChecks
{
    private static byte[] Pixel(PhotoAdjust a, byte r, byte g, byte b, byte alpha = 255) { var px = new byte[] { b, g, r, alpha }; a.Apply(px); return [px[2], px[1], px[0], px[3]]; }
    private static bool Is(byte[] px, int r, int g, int b) => Math.Abs(px[0] - r) <= 1 && Math.Abs(px[1] - g) <= 1 && Math.Abs(px[2] - b) <= 1 && px[3] == 255;

    public static List<GeometryCheck> Run()
    {
        var checks = new List<GeometryCheck>(); var none = new PhotoAdjust();
        bool same = none.IsNone && Enumerable.Range(0, 256).All(i => Pixel(none, (byte)i, (byte)(255 - i), 77).SequenceEqual(new byte[] { (byte)i, (byte)(255 - i), 77, 255 }));
        checks.Add(new("No adjustment leaves every tone alone", same, "All 256 levels unchanged"));
        // 128 grey is 21.6% light; one stop doubles it to 43.2%, which is 176 on screen.
        checks.Add(new("Exposure and brightness on a known pixel", Is(Pixel(new() { Exposure = 1 }, 128, 128, 128), 176, 176, 176) && Is(Pixel(new() { Brightness = 20 }, 128, 100, 50), 154, 126, 76), "One stop: 128 becomes 176. Brightness 20 adds 25.5"));
        checks.Add(new("Contrast and saturation on a known pixel", Is(Pixel(new() { Contrast = 50 }, 192, 64, 128), 255, 1, 129) && Is(Pixel(new() { Contrast = -100 }, 10, 200, 90), 128, 128, 128) && Is(Pixel(new() { Saturation = -100 }, 200, 100, 50), 118, 118, 118), "Contrast 50 doubles distance from mid grey; saturation −100 gives grey 118"));
        var dull = Enumerable.Range(60, 121).SelectMany(v => new[] { (byte)v, (byte)v, (byte)v, (byte)255 }).ToArray(); var (black, white) = PhotoAdjust.AutoLevels(dull); var levels = new PhotoAdjust { BlackPoint = black, WhitePoint = white };
        checks.Add(new("Auto levels stretch a dull photo", (black, white) == (60, 180) && Is(Pixel(levels, 60, 120, 180), 0, 128, 255) && PhotoAdjust.AutoLevels(Enumerable.Repeat((byte)255, 40).ToArray()) == (0, 255), "Tones 60–180 become 0–255; flat pictures are left alone"));
        checks.Add(new("Transparent and border areas print white", Pixel(new() { Exposure = -2 }, 0, 0, 0, 0).SequenceEqual(new byte[] { 255, 255, 255, 255 }), "Darkening a photo never tints its white border"));

        var two = IdGuide.Standard(50.8, 50.8); var start = two.Start(50.8); var ph = IdGuide.Standard(35, 45);
        bool standard = Math.Abs(two.HeadMin * .508 - 25) < .001 && Math.Abs(two.HeadMax * .508 - 35) < .001 && Math.Abs(two.EyeMin * .508 - 28) < .001 && two.Show && ph.Show && !IdGuide.Standard(101.6, 152.4).Show && two.Check(start, 50.8).Ok && ph.Check(ph.Start(45), 45).Ok;
        bool advice = two.Check(new(40, 30, 20), 50.8) is { Ok: false } small && small.Text.Contains("Zoom in") && two.Check(new(50, 30, 8), 50.8).Text.Contains("Zoom out") && two.Check(new(40, 24, 10), 50.8).Text.Contains("photo up") && two.Check(new(48, 38, 18), 50.8).Text.Contains("photo down");
        checks.Add(new("ID guides: standard sizes and advice", standard && advice, "2 × 2 in: head 25–35 mm, eyes 28–35 mm; 35 × 45 mm: head 32–36 mm"));
        checks.Add(Store()); return checks;
    }

    private static GeometryCheck Store()
    {
        var file = Path.Combine(Path.GetTempPath(), $"snapquest-check-{Guid.NewGuid():N}.db"); const string name = "Adjustments and guides are saved";
        try
        {
            var a = new PhotoAdjust { Exposure = .75, Brightness = -12, Contrast = 30, Saturation = 15, BlackPoint = 9, WhitePoint = 240 }; var job = new PrintJob { Items = [new() { SourcePath = "a.jpg", Adjust = a }] }; var guide = new IdGuide(60, 70, 50, 65, true);
            using (var store = new LocalStore(file)) { store.Save(job); store.SaveIdGuide(35, 45, guide); store.SetSetting("id-guide:" + IdGuide.Key(50.8, 50.8), "broken"); }
            using var again = new LocalStore(file); var old = System.Text.Json.JsonSerializer.Deserialize<PhotoItem>("{\"Exposure\":0,\"Contrast\":1}")!;
            return new(name, again.Load(job.Id)!.Items[0].Adjust == a && again.GetIdGuide(35, 45) == guide && again.GetIdGuide(50.8, 50.8) == IdGuide.Standard(50.8, 50.8) && old.Adjust.IsNone, "Exact reload; guides kept per size; older jobs open unadjusted");
        }
        catch (Exception ex) { return new(name, false, ex.Message); }
        finally { foreach (var f in new[] { file, file + "-wal", file + "-shm" }) try { File.Delete(f); } catch { } }
    }

    public static IEnumerable<GeometryCheck> Output(string photo, string output, string cache)
    {
        var im = ImagePipeline.Decode(photo); var before = File.ReadAllBytes(photo);
        var job = new PrintJob { Items = [new() { SourcePath = photo, PixelWidth = im.PixelWidth, PixelHeight = im.PixelHeight, FinishedWidthMm = 90, FinishedHeightMm = 54 }] }; var item = job.Items[0];
        byte[] Pdf(string name) { var path = Path.Combine(output, name); PdfExporter.Write(job, LayoutEngine.Pack(job), path, cache); return File.ReadAllBytes(path); }
        double Grey(BitmapSource b) { var c = new FormatConvertedBitmap(b, PixelFormats.Gray8, null, 0); var px = new byte[c.PixelWidth * c.PixelHeight]; c.CopyPixels(px, c.PixelWidth, 0); return px.Average(v => (double)v); }
        double Printed() => Grey((BitmapSource)MainWindow.BuildPrintPages(job, LayoutEngine.Pack(job), cache).Single().Drawing.Children.OfType<ImageDrawing>().Single().ImageSource);
        var plain = Pdf("unadjusted-proof.pdf"); bool repeat = plain.SequenceEqual(Pdf("unadjusted-proof.pdf")); double was = Printed();
        item.Adjust = new() { Exposure = 1, Saturation = -100 }; bool differs = !plain.SequenceEqual(Pdf("adjusted-proof.pdf")); double now = Printed(), file = Grey(ImagePipeline.Decode(Path.Combine(cache, item.Id + "_crop.jpg")));
        yield return new("Adjustments reach PDF and print alike", repeat && differs && now > was + 15 && Math.Abs(now - file) < .5, $"Average grey {was:0} before, {now:0} after one stop, same image in both");
        item.Adjust = new() { Exposure = -2 }; item.FitMode = true; item.FinishedWidthMm = item.FinishedHeightMm = 50.8; var fit = ImagePipeline.Decode(ImagePipeline.RenderCropJpeg(item, 50.8, 50.8, cache)); var corner = new byte[4]; fit.CopyPixels(new System.Windows.Int32Rect(5, 5, 1, 1), corner, 4, 0);
        yield return new("Fit borders stay white and originals untouched", corner.Take(3).All(v => v >= 254) && before.SequenceEqual(File.ReadAllBytes(photo)), "White border kept at −2 stops; source file identical");
    }
}
