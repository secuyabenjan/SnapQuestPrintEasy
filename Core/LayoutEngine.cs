namespace SnapQuestPhotoPrint.Core;

/// <summary>Single authoritative geometry in millimetres. Preview, PDF and print consume these placements.</summary>
public static class LayoutEngine
{
    public const double BorderMm = 0.2;
    public const double MarkLengthMm = 3;
    public const double MarkGapMm = 1.5;
    public static LayoutResult Pack(PrintJob job)
    {
        var result = new LayoutResult();
        double margin = job.MarginMm, gap = job.GapMm;
        double usableW = job.PaperWidthMm - 2 * margin, usableH = job.PaperHeightMm - 2 * margin;
        if (!double.IsFinite(margin) || !double.IsFinite(gap) || margin < 0 || gap < 0)
            result.Errors.Add("Enter non-negative numbers for margin and gap in mm.");
        if (usableW <= 0 || usableH <= 0)
            result.Errors.Add("Reduce the margin to leave space on the paper.");
        const double reach = MarkLengthMm + MarkGapMm;
        if (job.CutMarks && (margin < reach || gap < 2 * reach))
            result.Errors.Add($"Cut marks need at least {reach} mm margin and {2 * reach} mm gap. Increase both as needed or turn off cut marks.");
        if (job.Items.Any(i => i.Quantity is < 0 or > 10000))
            result.Errors.Add("Enter 0 to 10,000 copies per photo.");
        if (result.Errors.Count > 0) return result;
        var copies = job.Items.SelectMany(i => Enumerable.Repeat(i, i.Quantity)).ToList();
        if (copies.Count == 0) return result;

        int page = 0; double x = margin, y = margin, rowHeight = 0;
        foreach (var item in copies)
        {
            double w = item.FinishedWidthMm > 0 ? item.FinishedWidthMm : job.ItemWidthMm;
            double h = item.FinishedHeightMm > 0 ? item.FinishedHeightMm : job.ItemHeightMm;
            if (item.Rotation % 180 != 0) (w, h) = (h, w);
            bool rotated = item.Rotation % 180 != 0;
            bool autoRotated = false;
            // Rotate only when the original trim cannot fit an empty sheet.
            const double epsilon = 1e-9;
            if (w > usableW + epsilon || h > usableH + epsilon)
            {
                if (!job.AllowRotation || h > usableW + epsilon || w > usableH + epsilon)
                {
                    result.Errors.Add($"{item.Name} needs {w:0.###} × {h:0.###} mm. Choose larger paper or reduce the margin.");
                    return result;
                }
                (w, h) = (h, w);
                rotated = !rotated;
                autoRotated = true;
            }
            if (job.PrintPhotoBorder && Math.Min(w, h) <= 2 * BorderMm)
            {
                result.Errors.Add("Photo is too small for a border.");
                return result;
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
        if (result.Placements.Count != copies.Count) result.Errors.Add("Some copies could not be placed. Adjust paper, margins, or finished size before output.");
        foreach (var item in job.Items)
        {
            if (item.PixelWidth == 0 || item.PixelHeight == 0) result.Errors.Add($"{item.Name}: source image is missing or unreadable.");
            else
            {
                var dims = item.Rotation % 180 == 0 ? (item.PixelWidth, item.PixelHeight) : (item.PixelHeight, item.PixelWidth);
                var iw = item.FinishedWidthMm > 0 ? item.FinishedWidthMm : job.ItemWidthMm;
                var ih = item.FinishedHeightMm > 0 ? item.FinishedHeightMm : job.ItemHeightMm;
                if(item.Rotation%180!=0)(iw,ih)=(ih,iw);
                var aspect = iw / ih;
                var sourceAspect = (double)dims.Item1 / dims.Item2;
                double cropW = dims.Item1, cropH = dims.Item2;
                if (!item.FitMode)
                {
                    if (sourceAspect > aspect) cropW = dims.Item2 * aspect;
                    else cropH = dims.Item1 / aspect;
                }
                var ppi = Math.Min(cropW / (iw / 25.4), cropH / (ih / 25.4));
                if (ppi < 300) result.Warnings.Add($"{item.Name}: effective resolution about {ppi:0} PPI (target 300). You can review and continue.");
            }
        }
        return result;
    }
}
