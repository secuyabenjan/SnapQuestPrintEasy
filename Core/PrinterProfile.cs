using System.Text.Json.Serialization;

namespace SnapQuestPhotoPrint.Core;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ProfileState { Unverified, FirstProofMeasured, Verified }

/// <summary>Applied to the drawing only, from the top-left paper corner: printed = position × scale + offset.</summary>
public sealed record PrintCorrection(double ScaleX, double ScaleY, double OffsetXMm, double OffsetYMm)
{
    public bool IsNone => ScaleX == 1 && ScaleY == 1 && OffsetXMm == 0 && OffsetYMm == 0;
}

/// <summary>Ruler readings from a printed proof, in millimetres.</summary>
public sealed record ProofMeasurement(double HorizontalMm, double VerticalMm, double LeftMm, double TopMm);

/// <summary>Advice for the print area: whether corrections are used, and what staff should know first.</summary>
public sealed record ProfileStatus(bool UseCorrections, bool Warn, string Text);

public sealed class PrinterProfile
{
    public const double ToleranceMm = 0.5;
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string PrinterName { get; set; } = "";
    public string PaperName { get; set; } = "A4";
    // Stored as oriented, because left/right and top/bottom swap on the printer when a sheet is turned.
    public double PaperWidthMm { get; set; } = 210;
    public double PaperHeightMm { get; set; } = 297;
    public string MediaNotes { get; set; } = "";
    public bool Borderless { get; set; }
    /// <summary>Paper type, quality, colour and other driver options used for every print with this profile.</summary>
    public PrinterSettings Settings { get; set; } = new();
    public double ScaleXPercent { get; set; } = 100;
    public double ScaleYPercent { get; set; } = 100;
    public double OffsetXMm { get; set; }
    public double OffsetYMm { get; set; }
    public ProfileState State { get; set; }
    public DateTime? LastMeasuredAt { get; set; }
    public ProofMeasurement? Measured { get; set; }

    [JsonIgnore] public PrintCorrection Correction => new(ScaleXPercent / 100, ScaleYPercent / 100, OffsetXMm, OffsetYMm);
    /// <summary>Such as “Epson Premium Glossy · High · Color · Borderless”.</summary>
    [JsonIgnore] public string SettingsText
    {
        get
        {
            var parts = Settings.Choices.Where(c => !c.Feature.EndsWith("}PageBorderless")).Select(c => c.Label).ToList(); if (Borderless) parts.Add("Borderless");
            return parts.Count > 0 ? string.Join(" · ", parts) : Settings.DriverData is null ? "Printer's own default settings" : "Saved driver settings";
        }
    }
    public bool Fits(PrintJob job) => FitsPaper(job.PaperWidthMm, job.PaperHeightMm);
    [JsonIgnore] public string PaperText => $"{PaperName} {(PaperWidthMm > PaperHeightMm ? "Landscape" : "Portrait")}";
    [JsonIgnore] public string CorrectionText => FormattableString.Invariant($"Size {ScaleXPercent:0.00}% across, {ScaleYPercent:0.00}% down · Shift {Math.Abs(OffsetXMm):0.00} mm {(OffsetXMm < 0 ? "left" : "right")}, {Math.Abs(OffsetYMm):0.00} mm {(OffsetYMm < 0 ? "up" : "down")}");

    /// <summary>Returns a plain-language problem, or null when the readings are believable.</summary>
    public static string? CheckMeasurement(ProofMeasurement m, CalibrationProof proof)
    {
        static bool Near(double v, double expected) => double.IsFinite(v) && Math.Abs(v - expected) <= expected * .1;
        if (!Near(m.HorizontalMm, proof.HorizontalMm)) return $"The horizontal bar should be about {proof.HorizontalMm:0.#} mm. Check the ruler and enter millimetres.";
        if (!Near(m.VerticalMm, proof.VerticalMm)) return $"The vertical bar should be about {proof.VerticalMm:0.#} mm. Check the ruler and enter millimetres.";
        foreach (var v in new[] { m.LeftMm, m.TopMm })
            if (!double.IsFinite(v) || v < 0 || v > 25) return $"The corner mark should be about {CalibrationProof.MarkMm:0.#} mm from each paper edge. Check the ruler and enter millimetres.";
        return null;
    }

    public static bool WithinTolerance(ProofMeasurement m, CalibrationProof proof) =>
        new[] { m.HorizontalMm - proof.HorizontalMm, m.VerticalMm - proof.VerticalMm, m.LeftMm - CalibrationProof.MarkMm, m.TopMm - CalibrationProof.MarkMm }
            .All(d => Math.Abs(d) <= ToleranceMm + 1e-9);

    /// <summary>
    /// Records one measured proof. The first proof is printed without corrections and sets them. Later proofs are printed
    /// with the current corrections: inside tolerance verifies the profile, otherwise the remaining error is folded in.
    /// </summary>
    public void ApplyMeasurement(ProofMeasurement m, DateTime when)
    {
        var proof = new CalibrationProof(PaperWidthMm, PaperHeightMm);
        if (CheckMeasurement(m, proof) is string problem) throw new ArgumentException(problem);
        Measured = m; LastMeasuredAt = when;
        if (State != ProfileState.Unverified && WithinTolerance(m, proof)) { State = ProfileState.Verified; return; }
        if (State == ProfileState.Unverified) ClearCorrections();
        (ScaleXPercent, OffsetXMm) = Refine(ScaleXPercent, OffsetXMm, proof.HorizontalMm / m.HorizontalMm, m.LeftMm);
        (ScaleYPercent, OffsetYMm) = Refine(ScaleYPercent, OffsetYMm, proof.VerticalMm / m.VerticalMm, m.TopMm);
        State = ProfileState.FirstProofMeasured;
    }
    // The scale also moves the corner mark, so the shift is what is left after the new scale is applied.
    private static (double ScalePercent, double Offset) Refine(double scalePercent, double offset, double step, double markAt)
    {
        double shift = CalibrationProof.MarkMm - markAt * step;
        return (scalePercent * step, scalePercent / 100 * shift + offset);
    }
    private void ClearCorrections() { ScaleXPercent = ScaleYPercent = 100; OffsetXMm = OffsetYMm = 0; }
    public void Reset() { ClearCorrections(); State = ProfileState.Unverified; LastMeasuredAt = null; Measured = null; }

    public bool SameSetup(PrinterProfile other) => PrinterName == other.PrinterName && Borderless == other.Borderless && FitsPaper(other.PaperWidthMm, other.PaperHeightMm);
    private bool FitsPaper(double w, double h) => Math.Abs(w - PaperWidthMm) < .1 && Math.Abs(h - PaperHeightMm) < .1;

    public static ProfileStatus Check(PrinterProfile? p, string printerName, PrintJob job)
    {
        if (p is null) return new(false, true, "No printer profile chosen. Printed size has not been checked on this printer.");
        if (!p.PrinterName.Equals(printerName, StringComparison.OrdinalIgnoreCase))
            return new(false, true, $"Profile “{p.Name}” is for the printer {p.PrinterName}. Its corrections will not be used.");
        if (!p.FitsPaper(job.PaperWidthMm, job.PaperHeightMm))
            return new(false, true, $"Profile “{p.Name}” is for {p.PaperText}, not this sheet. Its corrections will not be used.");
        return p.State switch
        {
            ProfileState.Verified => new(true, false, $"Profile “{p.Name}” verified {p.LastMeasuredAt:d MMM yyyy}. Corrections are on."),
            ProfileState.FirstProofMeasured => new(true, true, $"Profile “{p.Name}” still needs its check proof. Corrections are on but not confirmed."),
            _ => new(false, true, $"Profile “{p.Name}” has not been calibrated yet.")
        };
    }
}

/// <summary>Reference marks shared by the PDF and the directly printed proof. All positions in millimetres from the top-left.</summary>
public sealed class CalibrationProof(double paperWidthMm, double paperHeightMm)
{
    public const double MarkMm = 10;
    public const double TextMm = 2.8;
    private const double HorizontalY = 27, VerticalX = 20, VerticalY = 37;
    public double HorizontalMm { get; } = Math.Min(100, Math.Max(20, paperWidthMm - 20));
    public double VerticalMm { get; } = Math.Min(100, Math.Max(20, paperHeightMm - VerticalY - 10));

    public IEnumerable<(double X1, double Y1, double X2, double Y2)> Lines
    {
        get
        {
            yield return (MarkMm - 4, MarkMm, MarkMm + 4, MarkMm);
            yield return (MarkMm, MarkMm - 4, MarkMm, MarkMm + 4);
            double right = MarkMm + HorizontalMm, bottom = VerticalY + VerticalMm;
            yield return (MarkMm, HorizontalY, right, HorizontalY);
            foreach (var x in new[] { MarkMm, right }) yield return (x, HorizontalY - 3, x, HorizontalY + 3);
            yield return (VerticalX, VerticalY, VerticalX, bottom);
            foreach (var y in new[] { VerticalY, bottom }) yield return (VerticalX - 3, y, VerticalX + 3, y);
        }
    }

    public IEnumerable<(double X, double Y, string Text)> Labels(PrintCorrection? correction)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        string h = HorizontalMm.ToString("0.##", inv), v = VerticalMm.ToString("0.##", inv), m = MarkMm.ToString("0.##", inv);
        yield return (17, 9, $"Corner mark: {m} mm from left paper edge");
        yield return (17, 13, $"and {m} mm from top paper edge");
        yield return (15, HorizontalY - 2, $"Horizontal bar: {h} mm");
        yield return (26, VerticalY + 6, $"Vertical bar: {v} mm");
        yield return (26, VerticalY + 14, correction is null ? "FIRST PROOF - no corrections" : "CHECK PROOF - corrections on");
        yield return (26, VerticalY + 19, "Print at Actual size / 100 percent.");
        yield return (26, VerticalY + 24, "Measure line centre to line centre.");
    }
}
