using System.Windows;
using System.Windows.Media;

namespace SnapQuestPhotoPrint.Core;

/// <summary>Printer correction math, calibration steps, storage and how corrections reach print and PDF output.</summary>
public static class ProfileChecks
{
    private static bool Near(double a, double b, double by = .0001) => Math.Abs(a - b) < by;

    // A pretend printer that stretches and shifts everything it prints.
    private static ProofMeasurement PrintAndMeasure(PrinterProfile p, double sx, double sy, double dx, double dy)
    {
        var proof = new CalibrationProof(p.PaperWidthMm, p.PaperHeightMm); var k = p.Correction; const double mark = CalibrationProof.MarkMm;
        return new(sx * k.ScaleX * proof.HorizontalMm, sy * k.ScaleY * proof.VerticalMm, sx * (mark * k.ScaleX + k.OffsetXMm) + dx, sy * (mark * k.ScaleY + k.OffsetYMm) + dy);
    }

    public static List<GeometryCheck> Run()
    {
        var checks = new List<GeometryCheck>(); var now = new DateTime(2026, 1, 2);
        var p = new PrinterProfile { Name = "Shop", PrinterName = "Printer A" };
        p.ApplyMeasurement(new(99, 100, 10, 10), now);
        checks.Add(new("Correction scale from measured bar", Near(p.ScaleXPercent, 101.0101) && p.ScaleYPercent == 100, $"99 mm on a 100 mm bar gives {p.ScaleXPercent:0.0000}%"));
        p = new PrinterProfile { Name = "Shop", PrinterName = "Printer A" };
        p.ApplyMeasurement(new(100, 100, 11.5, 9.25), now);
        checks.Add(new("Correction shift from corner mark", Near(p.OffsetXMm, -1.5) && Near(p.OffsetYMm, .75), $"{p.OffsetXMm:0.##} mm across, {p.OffsetYMm:0.##} mm down"));

        var q = new PrinterProfile { Name = "Drift", PrinterName = "Printer A" }; var steps = new List<ProfileState> { q.State };
        q.ApplyMeasurement(PrintAndMeasure(q, .985, 1.012, 1.2, -.8), now); steps.Add(q.State);
        var second = PrintAndMeasure(q, .985, 1.012, 1.2, -.8); var exact = new CalibrationProof(210, 297);
        checks.Add(new("Corrections cancel printer error", Near(second.HorizontalMm, exact.HorizontalMm) && Near(second.VerticalMm, exact.VerticalMm) && Near(second.LeftMm, 10) && Near(second.TopMm, 10), "Simulated 98.5% × 101.2% printer, shifted 1.2 / −0.8 mm"));
        q.ApplyMeasurement(PrintAndMeasure(q, .975, 1.012, 1.2, -.8), now); steps.Add(q.State);
        q.ApplyMeasurement(PrintAndMeasure(q, .975, 1.012, 1.2, -.8), now); steps.Add(q.State);
        checks.Add(new("Calibration state steps", steps.SequenceEqual([ProfileState.Unverified, ProfileState.FirstProofMeasured, ProfileState.FirstProofMeasured, ProfileState.Verified]), string.Join(" → ", steps)));
        var edge = new PrinterProfile(); edge.ApplyMeasurement(new(100, 100, 10, 10), now); bool needsSecond = edge.State == ProfileState.FirstProofMeasured;
        edge.ApplyMeasurement(new(100.5, 99.5, 10.5, 9.5), now); bool at = edge.State == ProfileState.Verified;
        edge.ApplyMeasurement(new(100.6, 100, 10, 10), now); bool over = edge.State == ProfileState.FirstProofMeasured;
        checks.Add(new("Verified only within 0.5 mm on a second proof", needsSecond && at && over, "0.5 mm passes, 0.6 mm returns to the check proof"));
        checks.Add(new("Unlikely readings refused", PrinterProfile.CheckMeasurement(new(10, 10, 1, 1), exact) is not null && PrinterProfile.CheckMeasurement(new(100, 100, double.NaN, 10), exact) is not null && PrinterProfile.CheckMeasurement(new(99, 101, 9, 11), exact) is null, "Centimetres or blanks cannot set corrections"));

        var a4 = new PrintJob(); var sideways = new PrintJob(); sideways.SetPaper(new("A4", 210, 297), true);
        bool right = PrinterProfile.Check(q, "Printer A", a4) is { UseCorrections: true, Warn: false };
        bool wrong = new[] { PrinterProfile.Check(q, "Printer B", a4), PrinterProfile.Check(q, "Printer A", sideways), PrinterProfile.Check(null, "Printer A", a4), PrinterProfile.Check(new PrinterProfile { PrinterName = "Printer A" }, "Printer A", a4) }.All(s => s is { UseCorrections: false, Warn: true });
        checks.Add(new("Profile must match printer and sheet", right && wrong, "Wrong printer, wrong orientation, none and uncalibrated all warn"));
        checks.Add(StoreRoundTrip(q));
        return checks;
    }

    private static GeometryCheck StoreRoundTrip(PrinterProfile p)
    {
        var file = Path.Combine(Path.GetTempPath(), $"snapquest-check-{Guid.NewGuid():N}.db"); const string name = "Saved profile survives an older database";
        try
        {
            var job = new PrintJob { Name = "Kept job" };
            using (var old = new LocalStore(file)) { old.Save(job); old.SetSetting("kept", "yes"); old.Exec("DROP TABLE printer_profiles; PRAGMA user_version=0;"); }
            using (var store = new LocalStore(file)) { p.MediaNotes = "Shop's glossy"; store.SaveProfile(p); }
            using var again = new LocalStore(file); var back = again.ListProfiles().Single();
            bool same = System.Text.Json.JsonSerializer.Serialize(back) == System.Text.Json.JsonSerializer.Serialize(p);
            bool kept = again.Load(job.Id)?.Name == "Kept job" && again.GetSetting("kept") == "yes";
            again.DeleteProfile(p.Id);
            return new(name, same && kept && again.ListProfiles().Count == 0, "Upgrade keeps jobs and settings; profile reloads exactly");
        }
        catch (Exception ex) { return new(name, false, ex.Message); }
        finally { foreach (var f in new[] { file, file + "-wal", file + "-shm" }) try { File.Delete(f); } catch { } }
    }

    public static IEnumerable<GeometryCheck> Output(PrintJob job, LayoutResult layout, string output, string cache)
    {
        var k = new PrintCorrection(1.01, .99, 1.5, -.75); const double u = 96 / 25.4; var first = layout.Placements[0];
        var plain = MainWindow.BuildPrintPages(job, layout, cache)[0].Drawing; var group = MainWindow.BuildPrintPages(job, layout, cache, k)[0].Drawing.Children.OfType<DrawingGroup>().Single();
        var want = new Rect((first.X * 1.01 + 1.5) * u, (first.Y * .99 - .75) * u, first.Width * 1.01 * u, first.Height * .99 * u);
        var got = group.Transform.TransformBounds(group.Children.OfType<ImageDrawing>().First().Rect); var before = plain.Children.OfType<ImageDrawing>().First().Rect;
        yield return new("Print corrections move and scale photos", Near(got.X, want.X, .001) && Near(got.Y, want.Y, .001) && Near(got.Width, want.Width, .001) && Near(got.Height, want.Height, .001) && Near(before.X, first.X * u, .001), "101% / 99%, 1.5 mm right, 0.75 mm up; job geometry unchanged");
        var pdf = Path.Combine(output, "corrected-proof.pdf"); PdfExporter.Write(job, layout, pdf, cache, k); var text = System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(pdf));
        double h = job.PaperHeightMm * 72 / 25.4; string F(double v) => v.ToString("0.########", System.Globalization.CultureInfo.InvariantCulture);
        yield return new("PDF corrections keep exact page size", text.Contains($"q 1.01 0 0 0.99 {F(1.5 * 72 / 25.4)} {F(h * .01 + .75 * 72 / 25.4)} cm") && text.Contains($"/MediaBox [0 0 {job.PaperWidthMm * 72 / 25.4:0.####} {h:0.####}]"), "Corrections wrap the drawing, not the page");
        var proof = MainWindow.BuildCalibrationPage(210, 297, null).Drawing; var bars = proof.Children.OfType<GeometryDrawing>().Select(d => d.Geometry).OfType<LineGeometry>().ToList();
        yield return new("Printed proof has 100 mm bars and corner mark", bars.Any(b => Near(b.EndPoint.X - b.StartPoint.X, 100 * u, .001)) && bars.Any(b => Near(b.EndPoint.Y - b.StartPoint.Y, 100 * u, .001)) && bars.Any(b => Near((b.StartPoint.X + b.EndPoint.X) / 2, 10 * u, .001) && Near(b.StartPoint.Y, 10 * u, .001)), "Native proof uses the same marks as the PDF");
    }
}
