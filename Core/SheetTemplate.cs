namespace SnapQuestPhotoPrint.Core;

/// <summary>One fixed photo position. Millimetres from the top-left of the sheet.</summary>
public sealed class TemplateSlot
{
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    /// <summary>0 or 90. At 90 the photo is cropped upright and then turned to lie sideways in the slot.</summary>
    public int Rotation { get; set; }
    public string Label { get; set; } = "";
    public TemplateSlot Copy() => (TemplateSlot)MemberwiseClone();
}

public sealed class SheetTemplate
{
    public const double NearEdgeMm = 3;
    private const double Epsilon = .001;
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string PaperName { get; set; } = "A4";
    public double PaperWidthMm { get; set; } = 210;
    public double PaperHeightMm { get; set; } = 297;
    public bool CutMarks { get; set; } = true;
    public bool SharedCutLines { get; set; }
    /// <summary>Corner marks need room between photos; shared lines sit in the paper margins only.</summary>
    private double MarkSpace => CutMarks && !SharedCutLines ? 2 * LayoutEngine.MarkReachMm : 0;
    [System.Text.Json.Serialization.JsonIgnore] public bool LinesUp => Slots.Count == 0 || LayoutEngine.LinesUp(Rects);
    [System.Text.Json.Serialization.JsonIgnore] public List<(double X, double Y, double Width, double Height)> Rects => Slots.Select(s => (s.X, s.Y, s.Width, s.Height)).ToList();
    public bool PrintPhotoBorder { get; set; }
    public List<TemplateSlot> Slots { get; set; } = [];

    public SheetTemplate Copy() => System.Text.Json.JsonSerializer.Deserialize<SheetTemplate>(System.Text.Json.JsonSerializer.Serialize(this))!;

    /// <summary>Slot numbers (from 1) are the order photos are placed in.</summary>
    public List<string> Validate()
    {
        var errors = new List<string>();
        if (Slots.Count == 0) errors.Add("Add at least one photo slot.");
        double edge = CutMarks ? LayoutEngine.MarkReachMm : 0;
        for (int i = 0; i < Slots.Count; i++)
        {
            var a = Slots[i];
            if (new[] { a.X, a.Y, a.Width, a.Height }.Any(v => !double.IsFinite(v)) || a.Width < 5 || a.Height < 5) { errors.Add($"Slot {i + 1} must be at least 5 × 5 mm."); continue; }
            if (a.X < -Epsilon || a.Y < -Epsilon || a.X + a.Width > PaperWidthMm + Epsilon || a.Y + a.Height > PaperHeightMm + Epsilon) errors.Add($"Slot {i + 1} goes off the paper.");
            else if (a.X < edge - Epsilon || a.Y < edge - Epsilon || a.X + a.Width > PaperWidthMm - edge + Epsilon || a.Y + a.Height > PaperHeightMm - edge + Epsilon)
                errors.Add($"Slot {i + 1} needs {edge} mm to the paper edge for cut marks.");
            for (int j = i + 1; j < Slots.Count; j++)
            {
                var b = Slots[j];
                if (Closer(a, b, 0)) errors.Add($"Slots {i + 1} and {j + 1} overlap.");
                else if (MarkSpace > 0 && Closer(a, b, MarkSpace)) errors.Add($"Slots {i + 1} and {j + 1} need a {MarkSpace} mm gap for cut marks.");
            }
        }
        return errors;
    }
    private static bool Closer(TemplateSlot a, TemplateSlot b, double gap) =>
        a.X < b.X + b.Width + gap - Epsilon && b.X < a.X + a.Width + gap - Epsilon && a.Y < b.Y + b.Height + gap - Epsilon && b.Y < a.Y + a.Height + gap - Epsilon;

    public bool NeedsBorderless => Slots.Any(s => s.X < NearEdgeMm || s.Y < NearEdgeMm || s.X + s.Width > PaperWidthMm - NearEdgeMm || s.Y + s.Height > PaperHeightMm - NearEdgeMm);

    /// <summary>Moves toward nearby slot edges, paper edges or centre lines, otherwise onto a 0.5 mm grid. Always stays on the paper.</summary>
    public (double X, double Y) Snap(TemplateSlot slot, double x, double y)
    {
        var others = Slots.Where(s => s != slot).ToList();
        return (Axis(x, slot.Width, PaperWidthMm, others.Select(s => (s.X, s.X + s.Width))), Axis(y, slot.Height, PaperHeightMm, others.Select(s => (s.Y, s.Y + s.Height))));
    }
    private double Axis(double at, double size, double paper, IEnumerable<(double From, double To)> others)
    {
        const double reach = 1.5; double edge = CutMarks ? LayoutEngine.MarkReachMm : 0, gap = MarkSpace;
        var stops = new List<double> { edge, paper - edge - size, (paper - size) / 2 };
        foreach (var (from, to) in others) stops.AddRange([from, to - size, to + gap, from - gap - size]);
        double best = stops.MinBy(s => Math.Abs(s - at)), to1 = Math.Abs(best - at) <= reach ? best : Math.Round(at * 2) / 2;
        return Math.Round(Math.Clamp(to1, 0, Math.Max(0, paper - size)), 3);
    }

    /// <summary>The first clear position for a new slot, or the top-left corner when the sheet is full.</summary>
    public TemplateSlot FreeSpot(double w, double h)
    {
        double edge = CutMarks ? LayoutEngine.MarkReachMm : 0, gap = MarkSpace;
        var xs = Slots.Select(s => s.X + s.Width + gap).Prepend(edge).Distinct().Order().ToList(); var ys = Slots.Select(s => s.Y + s.Height + gap).Prepend(edge).Distinct().Order().ToList();
        foreach (var y in ys) foreach (var x in xs)
        {
            var s = new TemplateSlot { X = Math.Round(x, 3), Y = Math.Round(y, 3), Width = w, Height = h };
            if (x + w <= PaperWidthMm - edge + Epsilon && y + h <= PaperHeightMm - edge + Epsilon && !Slots.Any(o => Closer(s, o, gap))) return s;
        }
        return new TemplateSlot { X = edge, Y = edge, Width = w, Height = h };
    }

    /// <summary>A centred grid of equal slots. Zero rows or columns means as many as fit.</summary>
    public static List<TemplateSlot> Grid(double paperW, double paperH, double w, double h, double gap, double margin, int columns = 0, int rows = 0, int rotation = 0)
    {
        if (w <= 0 || h <= 0 || gap < 0 || margin < 0) return [];
        int fitX = Math.Max(0, (int)Math.Floor((paperW - 2 * margin + gap + Epsilon) / (w + gap))), fitY = Math.Max(0, (int)Math.Floor((paperH - 2 * margin + gap + Epsilon) / (h + gap)));
        int nx = columns > 0 ? Math.Min(columns, fitX) : fitX, ny = rows > 0 ? Math.Min(rows, fitY) : fitY;
        double left = (paperW - nx * w - (nx - 1) * gap) / 2, top = (paperH - ny * h - (ny - 1) * gap) / 2;
        return (from r in Enumerable.Range(0, ny) from c in Enumerable.Range(0, nx)
                select new TemplateSlot { X = Math.Round(left + c * (w + gap), 3), Y = Math.Round(top + r * (h + gap), 3), Width = w, Height = h, Rotation = rotation }).ToList();
    }

    public static List<SheetTemplate> Examples() =>
    [
        new() { Name = "6 ID photos 2 × 2 in on 4 × 6 in", PaperName = "4 × 6 in stock", PaperWidthMm = 101.6, PaperHeightMm = 152.4, CutMarks = false, PrintPhotoBorder = true, Slots = Grid(101.6, 152.4, 50.8, 50.8, 0, 0) },
        new() { Name = "8 calling cards 90 × 54 mm on A4", Slots = Grid(210, 297, 90, 54, 9, 5, 2, 4) }
    ];
}
