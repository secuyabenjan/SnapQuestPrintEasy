using System.Globalization;
using System.Text;

namespace SnapQuestPhotoPrint.Core;

/// <summary>Minimal standards-based PDF 1.4 writer. Uses JPEG DCT streams and vector crop marks; no scaling.</summary>
public static class PdfExporter
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static string N(double v) => v.ToString("0.####", Inv);
    private static byte[] Ascii(string s) => Encoding.ASCII.GetBytes(s);
    private sealed record Obj(byte[] Bytes);
    public static void Write(PrintJob job, LayoutResult layout, string output, string cropDir, PrintCorrection? correction = null)
    {
        if (layout.Errors.Count > 0) throw new InvalidOperationException(string.Join(Environment.NewLine, layout.Errors));
        var objs = new List<Obj>();
        int Add(byte[] b) { objs.Add(new Obj(b)); return objs.Count; }
        int AddText(string s) => Add(Ascii(s));
        AddText("<< /Type /Catalog /Pages 2 0 R >>"); // 1
        AddText(""); // 2 placeholder page tree
        var pageRefs = new List<int>(); var embedded = new Dictionary<(string, double, double, bool), int>();
        for (int p = 0; p < layout.PageCount; p++)
        {
            var placed = layout.Placements.Where(x => x.Page == p).ToList();
            var images = new List<(Placement P, int ObjId, string Name)>();
            int k = 0;
            foreach (var pl in placed)
            {
                var key = (pl.Item.Id, Math.Round(pl.Width, 3), Math.Round(pl.Height, 3), pl.AutoRotated);
                if (embedded.TryGetValue(key, out int same)) { images.Add((pl, same, "Im" + (++k))); continue; }
                var path = ImagePipeline.RenderCropJpeg(pl.Item, pl.Width, pl.Height, cropDir, pl.AutoRotated);
                var bytes = File.ReadAllBytes(path); var imgId = Add(StreamObj($"<< /Type /XObject /Subtype /Image /Width {(int)Math.Round(pl.Width / 25.4 * 300)} /Height {(int)Math.Round(pl.Height / 25.4 * 300)} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode", bytes));
                embedded[key] = imgId; images.Add((pl, imgId, "Im" + (++k)));
            }
            double pageW = job.PaperWidthMm * 72 / 25.4, pageH = job.PaperHeightMm * 72 / 25.4;
            var c = new StringBuilder(BeginCorrection(correction, pageH));
            foreach (var (pl, img, name) in images)
            {
                double x = pl.X * 72 / 25.4, y = pageH - (pl.Y + pl.Height) * 72 / 25.4;
                double w = pl.Width * 72 / 25.4, h = pl.Height * 72 / 25.4;
                c.Append("q ").Append(N(x)).Append(' ').Append(N(y)).Append(' ').Append(N(w)).Append(' ').Append(N(h)).Append(" re W n\n")
                 .Append(N(w)).Append(" 0 0 ").Append(N(h)).Append(' ').Append(N(x)).Append(' ').Append(N(y)).Append(" cm /").Append(name).Append(" Do Q\n");
                if (job.PrintPhotoBorder)
                {
                    double stroke = LayoutEngine.BorderMm * 72 / 25.4;
                    c.Append($"q 0 G {N(stroke)} w {N(x + stroke/2)} {N(y + stroke/2)} {N(w - stroke)} {N(h - stroke)} re S Q\n");
                }
                if (layout.CornerMarks) AppendMarks(c, pl, pageH);
            }
            foreach (var l in layout.CutLines.Where(l => l.Page == p))
                c.Append($"0.35 w 0 G {N(l.X1 * 72 / 25.4)} {N(pageH - l.Y1 * 72 / 25.4)} m {N(l.X2 * 72 / 25.4)} {N(pageH - l.Y2 * 72 / 25.4)} l S\n");
            c.Append(EndCorrection(correction));
            var content = Ascii(c.ToString()); var contentId = Add(StreamObj("<<", content));
            var xobjects = string.Join(" ", images.Select(i => $"/{i.Name} {i.ObjId} 0 R"));
            var pageId = AddText($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {N(pageW)} {N(pageH)}] /Resources << /XObject << {xobjects} >> >> /Contents {contentId} 0 R >>");
            pageRefs.Add(pageId);
        }
        objs[1] = new Obj(Ascii($"<< /Type /Pages /Kids [{string.Join(" ", pageRefs.Select(i => $"{i} 0 R"))}] /Count {pageRefs.Count} >>"));
        using var fs = File.Create(output); fs.Write(Ascii("%PDF-1.4\n%âãÏÓ\n"));
        var offsets = new List<long> { 0 };
        for (int i = 0; i < objs.Count; i++) { offsets.Add(fs.Position); fs.Write(Ascii($"{i + 1} 0 obj\n")); fs.Write(objs[i].Bytes); fs.Write(Ascii("\nendobj\n")); }
        long xref = fs.Position; fs.Write(Ascii($"xref\n0 {objs.Count + 1}\n0000000000 65535 f \n"));
        for (int i = 1; i < offsets.Count; i++) fs.Write(Ascii(offsets[i].ToString("0000000000", Inv) + " 00000 n \n"));
        fs.Write(Ascii($"trailer\n<< /Size {objs.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF"));
    }
    public static void WriteCalibration(double paperWidthMm, double paperHeightMm, string output, PrintCorrection? correction = null)
    {
        var objs = new List<Obj>(); int Add(string s) { objs.Add(new Obj(Ascii(s))); return objs.Count; }
        Add("<< /Type /Catalog /Pages 2 0 R >>"); Add("");
        int font = Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        double u = 72 / 25.4, w = paperWidthMm * u, h = paperHeightMm * u;
        var proof = new CalibrationProof(paperWidthMm, paperHeightMm);
        var c = new StringBuilder(BeginCorrection(correction, h));
        c.Append("0.6 w 0 G\n");
        foreach (var l in proof.Lines) c.Append($"{N(l.X1 * u)} {N(h - l.Y1 * u)} m {N(l.X2 * u)} {N(h - l.Y2 * u)} l S\n");
        foreach (var t in proof.Labels(correction)) c.Append($"BT /F1 {N(CalibrationProof.TextMm * u)} Tf {N(t.X * u)} {N(h - t.Y * u)} Td ({t.Text}) Tj ET\n");
        c.Append(EndCorrection(correction));
        int stream = objs.Count + 1; objs.Add(new Obj(StreamObj("<<", Ascii(c.ToString()))));
        int page = Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {N(w)} {N(h)}] /Resources << /Font << /F1 {font} 0 R >> >> /Contents {stream} 0 R >>");
        objs[1] = new Obj(Ascii($"<< /Type /Pages /Kids [{page} 0 R] /Count 1 >>"));
        SavePdf(objs, output);
    }
    // Moves and scales the drawing from the top-left paper corner; the MediaBox stays exact.
    private static string BeginCorrection(PrintCorrection? k, double pageH)
    {
        if (k is null || k.IsNone) return "";
        const double u = 72 / 25.4;
        string S(double v) => v.ToString("0.########", Inv);
        return $"q {S(k.ScaleX)} 0 0 {S(k.ScaleY)} {S(k.OffsetXMm * u)} {S(pageH * (1 - k.ScaleY) - k.OffsetYMm * u)} cm\n";
    }
    private static string EndCorrection(PrintCorrection? k) => k is null || k.IsNone ? "" : "Q\n";
    private static void SavePdf(List<Obj> objs,string output)
    {
        using var fs=File.Create(output); fs.Write(Ascii("%PDF-1.4\n%âãÏÓ\n")); var offsets=new List<long>{0};
        for(int i=0;i<objs.Count;i++){offsets.Add(fs.Position);fs.Write(Ascii($"{i+1} 0 obj\n"));fs.Write(objs[i].Bytes);fs.Write(Ascii("\nendobj\n"));}
        long xref=fs.Position;fs.Write(Ascii($"xref\n0 {objs.Count+1}\n0000000000 65535 f \n"));
        for(int i=1;i<offsets.Count;i++)fs.Write(Ascii(offsets[i].ToString("0000000000",Inv)+" 00000 n \n"));
        fs.Write(Ascii($"trailer\n<< /Size {objs.Count+1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF"));
    }
    private static byte[] StreamObj(string dict, byte[] bytes)
    {
        using var ms = new MemoryStream(); var head = Ascii($"{dict} /Length {bytes.Length} >>\nstream\n"); ms.Write(head); ms.Write(bytes); ms.Write(Ascii("\nendstream")); return ms.ToArray();
    }
    private static void AppendMarks(StringBuilder c, Placement p, double pageH)
    {
        double u = 72 / 25.4, x = p.X * u, y = pageH - p.Y * u, w = p.Width * u, h = p.Height * u;
        double gap = LayoutEngine.MarkGapMm * u, len = LayoutEngine.MarkLengthMm * u;
        c.Append("0.35 w 0 G\n");
        // Four separated crop ticks at each trim corner, always outside the finished edge.
        foreach (var xx in new[] { x, x + w }) foreach (var yy in new[] { y, y - h })
        {
            double sx = xx == x ? -1 : 1, sy = yy == y ? 1 : -1;
            c.Append(N(xx + sx * gap)).Append(' ').Append(N(yy)).Append(" m ").Append(N(xx + sx * (gap + len))).Append(' ').Append(N(yy)).Append(" l\n")
             .Append(N(xx)).Append(' ').Append(N(yy + sy * gap)).Append(" m ").Append(N(xx)).Append(' ').Append(N(yy + sy * (gap + len))).Append(" l\n");
        }
        c.Append("S\n");
    }
}
