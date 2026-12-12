using System.Text.Json.Serialization;
using System.Windows.Media.Imaging;

namespace SnapQuestPhotoPrint.Core;

public sealed class PhotoItem : System.ComponentModel.INotifyPropertyChanged
{
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Tells the photo row on screen to show the latest values.</summary>
    public void Refresh() => PropertyChanged?.Invoke(this, new(null));
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string SourcePath { get; set; } = "";
    public string Name => Path.GetFileName(SourcePath);
    public int PixelWidth { get; set; }
    public int PixelHeight { get; set; }
    public int Quantity { get; set; } = 1;
    public string PresetName { get; set; } = "";
    public double FinishedWidthMm { get; set; }
    public double FinishedHeightMm { get; set; }
    [JsonIgnore] public double OutputWidthMm { get; set; }
    [JsonIgnore] public double OutputHeightMm { get; set; }
    public double CropX { get; set; }
    public double CropY { get; set; }
    public double Zoom { get; set; } = 1;
    public int Rotation { get; set; }
    public PhotoAdjust Adjust { get; set; } = new();
    public bool FitMode { get; set; }
    [JsonIgnore] public BitmapSource? Thumbnail { get; set; }
    [JsonIgnore] public string Info => Missing ? "File is missing" : $"{PixelWidth} × {PixelHeight} px";
    [JsonIgnore] public bool Missing => !File.Exists(SourcePath);
}

public sealed class PrintJob
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Untitled job";
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
    public string PresetName { get; set; } = "ID photo · 2 × 2 in";
    public double ItemWidthMm { get; set; } = 50.8;
    public double ItemHeightMm { get; set; } = 50.8;
    public string PaperName { get; set; } = "A4";
    public double PaperWidthMm { get; set; } = 210;
    public double PaperHeightMm { get; set; } = 297;
    public double MarginMm { get; set; } = 5;
    public double GapMm { get; set; } = 9;
    public bool PrintPhotoBorder { get; set; }
    [JsonIgnore] public bool Landscape => PaperWidthMm > PaperHeightMm;

    public void SetPaper(PaperPreset stock, bool landscape)
    {
        PaperName = stock.Name;
        var shortSide = Math.Min(stock.WidthMm, stock.HeightMm);
        var longSide = Math.Max(stock.WidthMm, stock.HeightMm);
        PaperWidthMm = landscape ? longSide : shortSide;
        PaperHeightMm = landscape ? shortSide : longSide;
    }

    // Windows applies orientation to the unrotated media.
    public void ApplyPaper(System.Printing.PrintTicket ticket)
    {
        const double scale = 96 / 25.4;
        ticket.PageMediaSize = new System.Printing.PageMediaSize(
            Math.Min(PaperWidthMm, PaperHeightMm) * scale, Math.Max(PaperWidthMm, PaperHeightMm) * scale);
        ticket.PageOrientation = Landscape ? System.Printing.PageOrientation.Landscape : System.Printing.PageOrientation.Portrait;
    }

    public bool CutMarks { get; set; } = true;
    /// <summary>With cut marks on, draws one line per cut in the paper margins instead of marks at every photo corner.</summary>
    public bool SharedCutLines { get; set; }
    public bool AllowRotation { get; set; } = true;
    /// <summary>Photo prints (not ID photos or cards) follow the photo: a landscape photo prints as 6 × 4. Off in jobs saved before this existed.</summary>
    public bool MatchPhotoShape { get; set; }
    public string PrinterName { get; set; } = "(Choose printer)";
    /// <summary>The job's own copy of a fixed layout, or null to arrange photos automatically.</summary>
    public SheetTemplate? Template { get; set; }
    public void UseTemplate(SheetTemplate? template)
    {
        Template = template?.Copy(); if (template is null) return;
        PaperName = template.PaperName; PaperWidthMm = template.PaperWidthMm; PaperHeightMm = template.PaperHeightMm;
        CutMarks = template.CutMarks; SharedCutLines = template.SharedCutLines; PrintPhotoBorder = template.PrintPhotoBorder;
    }
    public List<PhotoItem> Items { get; set; } = [];
}

public sealed record SizePreset(string Name, double WidthMm, double HeightMm, string Behavior = "Fill");
public sealed record PaperPreset(string Name, double WidthMm, double HeightMm);
public sealed record Placement(PhotoItem Item, int Page, double X, double Y, double Width, double Height, bool Rotated, bool AutoRotated = false);
/// <summary>One printed cutting line in millimetres, always outside the photos.</summary>
public sealed record CutLine(int Page, double X1, double Y1, double X2, double Y2);
public sealed class LayoutResult
{
    /// <summary>What actually prints: corner marks, shared lines, or neither.</summary>
    public bool CornerMarks { get; set; }
    /// <summary>Each photo is the same size as the paper and covers it, with no margin or marks.</summary>
    public bool FullSheet { get; set; }
    public List<CutLine> CutLines { get; } = [];
    public List<Placement> Placements { get; } = [];
    public int PageCount { get; set; }
    public List<string> Errors { get; } = [];
    public List<string> Warnings { get; } = [];
    public int TotalCopies => Placements.Count;
}
