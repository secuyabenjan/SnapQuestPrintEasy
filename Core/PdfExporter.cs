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
    public static void Write(PrintJob job, LayoutResult layout, string output, string cropDir)
    {
        if (layout.Errors.Count > 0) throw new InvalidOperationException(string.Join(Environment.NewLine, layout.Errors));
        var objs = new List<Obj>();
        int Add(byte[] b) { objs.Add(new Obj(b)); return objs.Count; }
        int AddText(string s) => Add(Ascii(s));
        AddText("<< /Type /Catalog /Pages 2 0 R >>"); // 1
        AddText(""); // 2 placeholder page tree
        var pageRefs = new List<int>();
        for (int p = 0; p < layout.PageCount; p++)
        {
            var placed = layout.Placements.Where(x => x.Page == p).ToList();
            var images = new List<(Placement P, int ObjId, string Name)>();
            int k = 0;
            foreach (var pl in placed)
            {
                var path = ImagePipeline.RenderCropJpeg(pl.Item, pl.Width, pl.Height, cropDir, pl.AutoRotated);
                var bytes = File.ReadAllBytes(path); var imgId = Add(StreamObj($"<< /Type /XObject /Subtype /Image /Width {(int)Math.Round(pl.Width / 25.4 * 300)} /Height {(int)Math.Round(pl.Height / 25.4 * 300)} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode", bytes));
                images.Add((pl, imgId, "Im" + (++k)));
            }
            double pageW = job.PaperWidthMm * 72 / 25.4, pageH = job.PaperHeightMm * 72 / 25.4;
            var c = new StringBuilder();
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
                if (job.CutMarks) AppendMarks(c, pl, pageH);
            }
            var content = Ascii(c.ToString()); var contentId = Add(StreamObj("", content));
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
    public static void WriteCalibration(double paperWidthMm, double paperHeightMm, string output)
    {
        var objs = new List<Obj>(); int Add(string s) { objs.Add(new Obj(Ascii(s))); return objs.Count; }
        Add("<< /Type /Catalog /Pages 2 0 R >>"); Add("");
        int font=Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        double w=paperWidthMm*72/25.4,h=paperHeightMm*72/25.4,unit=72/25.4;
        double hx=Math.Min(100,Math.Max(20,paperWidthMm-20)), vy=Math.Min(100,Math.Max(20,paperHeightMm-45));
        var c=new StringBuilder();
        c.Append("0.8 w 0 G\n");
        double x=10*unit,y=h-20*unit;
        c.Append(N(x)).Append(' ').Append(N(y)).Append(" m ").Append(N(x+hx*unit)).Append(' ').Append(N(y)).Append(" l S\n");
        c.Append(N(x)).Append(' ').Append(N(y-3*unit)).Append(" m ").Append(N(x)).Append(' ').Append(N(y+3*unit)).Append(" l S\n");
        c.Append(N(x+hx*unit)).Append(' ').Append(N(y-3*unit)).Append(" m ").Append(N(x+hx*unit)).Append(' ').Append(N(y+3*unit)).Append(" l S\n");
        double vx=20*unit,vy0=h-35*unit;
        c.Append(N(vx)).Append(' ').Append(N(vy0)).Append(" m ").Append(N(vx)).Append(' ').Append(N(vy0-vy*unit)).Append(" l S\n");
        c.Append(N(vx-3*unit)).Append(' ').Append(N(vy0)).Append(" m ").Append(N(vx+3*unit)).Append(' ').Append(N(vy0)).Append(" l S\n");
        c.Append(N(vx-3*unit)).Append(' ').Append(N(vy0-vy*unit)).Append(" m ").Append(N(vx+3*unit)).Append(' ').Append(N(vy0-vy*unit)).Append(" l S\n");
        c.Append("BT /F1 10 Tf ").Append(N(x)).Append(' ').Append(N(y+8*unit)).Append(" Td (Horizontal reference: ").Append(N(hx)).Append(" mm) Tj ET\n");
        c.Append("BT /F1 10 Tf ").Append(N(vx+5*unit)).Append(' ').Append(N(vy0-vy*unit)).Append(" Td (Vertical reference: ").Append(N(vy)).Append(" mm) Tj ET\n");
        c.Append("BT /F1 9 Tf 10 ").Append(N(h-8*unit)).Append(" Td (Print at Actual size / 100 percent. Measure both references with a ruler.) Tj ET\n");
        int stream=objs.Count+1; objs.Add(new Obj(StreamObj("",Ascii(c.ToString()))));
        int page=Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {N(w)} {N(h)}] /Resources << /Font << /F1 {font} 0 R >> >> /Contents {stream} 0 R >>");
        objs[1]=new Obj(Ascii($"<< /Type /Pages /Kids [{page} 0 R] /Count 1 >>"));
        SavePdf(objs,output);
    }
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
