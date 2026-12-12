using System.Printing;
using System.Text.Json;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Xps;

namespace SnapQuestPhotoPrint.Core;

/// <summary>Renders each different crop once per run, however many copies there are.</summary>
public sealed class CropCache(string folder)
{
    private readonly Dictionary<(string, double, double, bool), BitmapImage> _images = [];
    public BitmapImage Get(Placement p)
    {
        var key = (p.Item.Id, Math.Round(p.Width, 3), Math.Round(p.Height, 3), p.AutoRotated);
        if (!_images.TryGetValue(key, out var image)) _images[key] = image = ImagePipeline.LoadFresh(ImagePipeline.RenderCropJpeg(p.Item, p.Width, p.Height, folder, p.AutoRotated));
        return image;
    }
}

/// <summary>Sends the chosen sheets to the printer as one print job, drawing one sheet at a time.</summary>
public sealed class SheetPaginator(PrintJob job, LayoutResult layout, IReadOnlyList<int> sheets, string folder, PrintCorrection? correction) : DocumentPaginator
{
    private readonly CropCache _crops = new(folder);
    public override DocumentPage GetPage(int n) { var size = PageSize; return new DocumentPage(MainWindow.BuildPrintPage(job, layout, sheets[n], _crops.Get, correction), size, new Rect(size), new Rect(size)); }
    public override bool IsPageCountValid => true;
    public override int PageCount => sheets.Count;
    public override Size PageSize { get => new(job.PaperWidthMm * 96 / 25.4, job.PaperHeightMm * 96 / 25.4); set { } }
    public override IDocumentPaginatorSource? Source => null;
}

/// <summary>A print job with the driver settings already checked.</summary>
public sealed record PreparedPrint(string Printer, string TicketXml, List<string> Problems);

public static class PrintService
{
    /// <summary>Printing objects belong to one thread and drivers can be slow, so each request gets its own.</summary>
    public static Task<T> OnPrinterThread<T>(Func<T> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { var result = work(); Dispatcher.CurrentDispatcher.InvokeShutdown(); done.SetResult(result); }
            catch (Exception ex) { Dispatcher.CurrentDispatcher.InvokeShutdown(); done.SetException(ex); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); return done.Task;
    }

    public static async Task<PreparedPrint> Prepare(string printer, PrinterSettings? settings, double paperWidthMm, double paperHeightMm)
    {
        var options = await PrinterDriver.OptionsFor(printer);
        return await OnPrinterThread(() =>
        {
            using var server = new LocalPrintServer(); using var queue = server.GetPrintQueue(printer);
            var (ticket, problems) = PrinterDriver.Build(queue, options, settings, new PrintJob { PaperWidthMm = paperWidthMm, PaperHeightMm = paperHeightMm });
            if (options is null) problems.Add("The printer driver did not list its settings. Check the paper and quality in “Printer window…” first.");
            return new PreparedPrint(printer, PrinterDriver.ToXml(ticket), problems);
        });
    }

    /// <summary>Prints a private copy of the job, so staff can carry on working while it is sent.</summary>
    public static Task<int> Print(PreparedPrint prepared, PrintJob job, IReadOnlyList<int> sheets, string folder, PrintCorrection? correction)
    {
        var copy = JsonSerializer.Deserialize<PrintJob>(JsonSerializer.Serialize(job))!;
        return OnPrinterThread(() =>
        {
            using var server = new LocalPrintServer(); using var queue = server.GetPrintQueue(prepared.Printer);
            queue.CurrentJobSettings.Description = "Snap Quest Photo Print · " + copy.Name;
            return Write(PrintQueue.CreateXpsDocumentWriter(queue), PrinterDriver.FromXml(prepared.TicketXml), copy, sheets, folder, correction);
        });
    }

    internal static int Write(XpsDocumentWriter writer, PrintTicket ticket, PrintJob job, IReadOnlyList<int> sheets, string folder, PrintCorrection? correction)
    {
        var layout = LayoutEngine.Pack(job); if (layout.Errors.Count > 0) throw new InvalidOperationException(layout.Errors[0]);
        writer.Write(new SheetPaginator(job, layout, sheets, folder, correction), ticket); return sheets.Count;
    }
}
