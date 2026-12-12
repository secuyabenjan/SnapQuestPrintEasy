namespace SnapQuestPhotoPrint.Core;

/// <summary>Single authoritative geometry in millimetres. Preview, PDF and print consume these placements.</summary>
public static class LayoutEngine
{
    public const double BorderMm = 0.2;
    public const double MarkLengthMm = 3;
    public const double MarkGapMm = 1.5;
    public const double MarkReachMm = MarkLengthMm + MarkGapMm;
    public static LayoutResult Pack(PrintJob job)
    {
        if (job.Template is not null) return Place(job, job.Template);
        var result = new LayoutResult();
        if (FullSheets(job) is LayoutResult full) return full;
        double margin = job.MarginMm, gap = job.GapMm;
        double usableW = job.PaperWidthMm - 2 * margin, usableH = job.PaperHeightMm - 2 * margin;
        if (!double.IsFinite(margin) || !double.IsFinite(gap) || margin < 0 || gap < 0)
            result.Errors.Add("Enter non-negative numbers for margin and gap in mm.");
        if (usableW <= 0 || usableH <= 0)
            result.Errors.Add("Reduce the margin to leave space on the paper.");
        const double reach = MarkReachMm;
        if (job.CutMarks && job.SharedCutLines && margin < reach)
            result.Errors.Add($"Shared cut lines need at least {reach} mm margin. Increase it or turn off cut marks.");
        else if (job.CutMarks && !job.SharedCutLines && (margin < reach || gap < 2 * reach))
            result.Errors.Add($"Cut marks need at least {reach} mm margin and {2 * reach} mm gap. Increase both as needed or turn off cut marks.");
        if (job.Items.Any(i => i.Quantity is < 0 or > 10000))
            result.Errors.Add("Enter 0 to 10,000 copies per photo.");
        if (result.Errors.Count > 0) return result;
        var copies = job.Items.SelectMany(i => Enumerable.Repeat(i, i.Quantity)).ToList();
        if (copies.Count == 0) return result;

        if (!Fill(result, job, copies, usableW, usableH, false)) return result;
        if (job.AllowRotation && result.PageCount > 1)
        {
            // Turning every photo sideways on the sheet sometimes fits more, such as two 4R prints on A4.
            var turned = new LayoutResult(); if (Fill(turned, job, copies, usableW, usableH, true) && turned.PageCount < result.PageCount) result = turned;
        }
        if (result.Placements.Count != copies.Count) result.Errors.Add("Some copies could not be placed. Adjust paper, margins, or finished size before output.");
        SetCutMarks(result, job);
        foreach (var item in job.Items)
        {
            if (item.PixelWidth == 0 || item.PixelHeight == 0) result.Errors.Add($"{item.Name}: source image is missing or unreadable.");
            else
            {
                var (iw, ih) = Finished(job, item);
                if(item.Rotation%180!=0)(iw,ih)=(ih,iw);
                CheckResolution(result, item, iw, ih);
            }
        }
        return result;
    }

    /// <summary>A 4R photo on 4 × 6 in paper needs no margin or cut marks, so it simply covers the sheet. Null when any photo is another size.</summary>
    private static LayoutResult? FullSheets(PrintJob job)
    {
        const double near = 1; var used = job.Items.Where(i => i.Quantity != 0).ToList(); if (used.Count == 0 || used.Any(i => i.Quantity is < 0 or > 10000)) return null;
        var result = new LayoutResult { FullSheet = true }; bool Covers(double w, double h) => Math.Abs(w - job.PaperWidthMm) <= near && Math.Abs(h - job.PaperHeightMm) <= near;
        foreach (var item in used)
        {
            var (w, h) = Finished(job, item); bool turned = item.Rotation % 180 != 0; if (turned) (w, h) = (h, w);
            bool auto = !Covers(w, h); if (auto && !(job.AllowRotation && Covers(h, w))) return null;
            for (int n = 0; n < item.Quantity; n++) result.Placements.Add(new(item, result.Placements.Count, 0, 0, auto ? h : w, auto ? w : h, turned != auto, auto));
            if (item.PixelWidth == 0 || item.PixelHeight == 0) result.Errors.Add($"{item.Name}: source image is missing or unreadable."); else CheckResolution(result, item, w, h);
        }
        result.PageCount = result.Placements.Count; return result;
    }

    public const double PhotoPrintMm = 80;
    /// <summary>Finished size before any rotation, turned to match the photo's own shape when the job asks for that.</summary>
    public static (double W, double H) Finished(PrintJob job, PhotoItem item)
    {
        double w = item.FinishedWidthMm > 0 ? item.FinishedWidthMm : job.ItemWidthMm, h = item.FinishedHeightMm > 0 ? item.FinishedHeightMm : job.ItemHeightMm;
        bool opposite = w != h && item.PixelWidth != item.PixelHeight && w > h != item.PixelWidth > item.PixelHeight;
        return job.MatchPhotoShape && opposite && Math.Min(w, h) >= PhotoPrintMm ? (h, w) : (w, h);
    }

    private static bool Fill(LayoutResult result, PrintJob job, List<PhotoItem> copies, double usableW, double usableH, bool turnAll)
    {
        double margin = job.MarginMm, gap = job.GapMm; int page = 0; double x = margin, y = margin, rowHeight = 0;
        foreach (var item in copies)
        {
            var (w, h) = Finished(job, item);
            if (item.Rotation % 180 != 0) (w, h) = (h, w);
            bool rotated = item.Rotation % 180 != 0;
            bool autoRotated = false;
            // Rotate when the original trim cannot fit an empty sheet, or when trying the whole sheet sideways.
            const double epsilon = 1e-9;
            if (w > usableW + epsilon || h > usableH + epsilon || turnAll && h <= usableW + epsilon && w <= usableH + epsilon)
            {
                if (!job.AllowRotation || h > usableW + epsilon || w > usableH + epsilon)
                {
                    result.Errors.Add($"{item.Name} needs {w:0.###} × {h:0.###} mm. Choose larger paper or reduce the margin.");
                    return false;
                }
                (w, h) = (h, w);
                rotated = !rotated;
                autoRotated = true;
            }
            if (job.PrintPhotoBorder && Math.Min(w, h) <= 2 * BorderMm)
            {
                result.Errors.Add("Photo is too small for a border.");
                return false;
            }
            if (x + w > margin + usableW + epsilon)
            {
                x = margin;
                y += rowHeight + gap;
                rowHeight = 0;
            }
            if (y + h > margin + usableH + epsilon)
            {
                page++;
                x = y = margin;
                rowHeight = 0;
            }
            result.Placements.Add(new Placement(item, page, x, y, w, h, rotated, autoRotated));
            x += w + gap;
            rowHeight = Math.Max(rowHeight, h);
        }
        result.PageCount = result.Placements.Count == 0 ? 0 : result.Placements.Max(p => p.Page) + 1;
        return true;
    }

    /// <summary>Photos fill the template's slots in order, continuing onto extra sheets. Slot positions are used exactly.</summary>
    private static LayoutResult Place(PrintJob job, SheetTemplate template)
    {
        var result = new LayoutResult(); result.Errors.AddRange(template.Validate());
        if (job.Items.Any(i => i.Quantity is < 0 or > 10000)) result.Errors.Add("Enter 0 to 10,000 copies per photo.");
        if (result.Errors.Count > 0) return result;
        int n = 0, slots = template.Slots.Count;
        foreach (var item in job.Items.SelectMany(i => Enumerable.Repeat(i, i.Quantity)))
        {
            var s = template.Slots[n % slots];
            result.Placements.Add(new Placement(item, n / slots, s.X, s.Y, s.Width, s.Height, s.Rotation % 180 != 0, s.Rotation % 180 != 0)); n++;
        }
        result.PageCount = (n + slots - 1) / slots;
        foreach (var item in job.Items.Where(i => i.PixelWidth == 0 || i.PixelHeight == 0)) result.Errors.Add($"{item.Name}: source image is missing or unreadable.");
        if (result.Errors.Count > 0) return result;
        foreach (var group in result.Placements.GroupBy(p => p.Item))
        {
            var big = group.MaxBy(p => p.Width * p.Height)!;
            CheckResolution(result, big.Item, big.AutoRotated ? big.Height : big.Width, big.AutoRotated ? big.Width : big.Height);
        }
        SetCutMarks(result, job);
        if (template.NeedsBorderless) result.Warnings.Add("Some slots are very close to the paper edge. Use borderless printing or the edges may be cut off.");
        return result;
    }
    private static void SetCutMarks(LayoutResult result, PrintJob job)
    {
        if (!job.CutMarks || result.Placements.Count == 0) return;
        if (!job.SharedCutLines) { result.CornerMarks = true; return; }
        var pages = result.Placements.GroupBy(p => p.Page).Select(g => (Page: g.Key, Photos: g.Select(p => (p.X, p.Y, p.Width, p.Height)).ToList())).ToList();
        if (pages.All(p => LinesUp(p.Photos))) { foreach (var p in pages) result.CutLines.AddRange(SharedLines(p.Page, p.Photos, job.PaperWidthMm, job.PaperHeightMm)); return; }
        result.CornerMarks = pages.All(p => RoomForCorners(p.Photos));
        result.Warnings.Insert(0, "Photos do not line up in a grid, so shared cut lines cannot be used. " + (result.CornerMarks ? "Corner marks will print instead." : "No cut marks will print. Use one photo size, or turn off shared cut lines and use a 9 mm gap."));
    }

    /// <summary>True when every straight cut across the sheet, at each photo edge, misses the inside of every photo.</summary>
    public static bool LinesUp(List<(double X, double Y, double Width, double Height)> photos)
    {
        const double e = .01;
        return Cuts(photos.Select(p => (p.X, p.Width))).All(x => !photos.Any(p => x > p.X + e && x < p.X + p.Width - e))
            && Cuts(photos.Select(p => (p.Y, p.Height))).All(y => !photos.Any(p => y > p.Y + e && y < p.Y + p.Height - e));
    }
    private static List<double> Cuts(IEnumerable<(double At, double Size)> edges)
    {
        var cuts = new List<double>();
        foreach (var v in edges.SelectMany(p => new[] { p.At, p.At + p.Size }).Order()) if (cuts.Count == 0 || v - cuts[^1] > .01) cuts.Add(v);
        return cuts;
    }
    private static bool RoomForCorners(List<(double X, double Y, double Width, double Height)> photos)
    {
        const double gap = 2 * MarkReachMm - .001;
        return !photos.Where((a, i) => photos.Skip(i + 1).Any(b => a.X < b.X + b.Width + gap && b.X < a.X + a.Width + gap && a.Y < b.Y + b.Height + gap && b.Y < a.Y + a.Height + gap)).Any();
    }

    /// <summary>For each cut, a line from the paper edge to just short of the photos, on both sides of the sheet.</summary>
    public static IEnumerable<CutLine> SharedLines(int page, List<(double X, double Y, double Width, double Height)> photos, double paperW, double paperH)
    {
        double left = photos.Min(p => p.X) - MarkGapMm, top = photos.Min(p => p.Y) - MarkGapMm, right = photos.Max(p => p.X + p.Width) + MarkGapMm, bottom = photos.Max(p => p.Y + p.Height) + MarkGapMm;
        foreach (var x in Cuts(photos.Select(p => (p.X, p.Width)))) { yield return new(page, x, 0, x, top); yield return new(page, x, bottom, x, paperH); }
        foreach (var y in Cuts(photos.Select(p => (p.Y, p.Height)))) { yield return new(page, 0, y, left, y); yield return new(page, right, y, paperW, y); }
    }
    private static void CheckResolution(LayoutResult result, PhotoItem item, double iw, double ih)
    {
        var (pw, ph) = item.Rotation % 180 == 0 ? (item.PixelWidth, item.PixelHeight) : (item.PixelHeight, item.PixelWidth);
        double aspect = iw / ih, sourceAspect = (double)pw / ph, cropW = pw, cropH = ph;
        if (!item.FitMode)
        {
            if (sourceAspect > aspect) cropW = ph * aspect;
            else cropH = pw / aspect;
        }
        var ppi = Math.Min(cropW / (iw / 25.4), cropH / (ih / 25.4));
        if (Math.Round(ppi) < 300) result.Warnings.Add($"{item.Name}: effective resolution about {ppi:0} PPI (target 300). You can review and continue.");
    }
}
