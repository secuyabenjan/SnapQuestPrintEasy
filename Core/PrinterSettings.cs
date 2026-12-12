using System.Collections.Concurrent;
using System.Globalization;
using System.Printing;
using System.Printing.Interop;
using System.Runtime.InteropServices;
using System.Xml.Linq;

namespace SnapQuestPhotoPrint.Core;

/// <summary>One saved driver option, such as paper type = Epson Premium Glossy. Names are full print schema names; the label is the driver's own wording.</summary>
public sealed record PrinterChoice(string Feature, string Option, string Label);

public sealed class PrinterSettings
{
    public List<PrinterChoice> Choices { get; set; } = [];
    /// <summary>The driver's complete settings (DEVMODE, base64), including vendor options the app has no list for.</summary>
    public string? DriverData { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public bool IsEmpty => Choices.Count == 0 && DriverData is null;
    public PrinterChoice? Find(string feature) => Choices.FirstOrDefault(c => XName.Get(c.Feature).LocalName == feature);
    public void Set(PrinterChoice choice) { Choices.RemoveAll(c => c.Feature == choice.Feature); Choices.Add(choice); }
    public void Clear(string feature) => Choices.RemoveAll(c => XName.Get(c.Feature).LocalName == feature);
}

public sealed record DriverOption(string Name, string Label, double WidthMm, double HeightMm);
public sealed record DriverFeature(string Name, string Label, List<DriverOption> Options) { public string LocalName => XName.Get(Name).LocalName; }

/// <summary>What the chosen printer really offers, read from its driver.</summary>
public sealed class PrinterOptions
{
    internal static readonly XNamespace Psf = "http://schemas.microsoft.com/windows/2003/08/printing/printschemaframework";
    internal static readonly XNamespace Psk = "http://schemas.microsoft.com/windows/2003/08/printing/printschemakeywords";
    public List<DriverFeature> Features { get; } = [];

    /// <summary>The lists staff choose from. Resolution is offered only when the driver has no quality list.</summary>
    public IEnumerable<DriverFeature> Shown
    {
        get
        {
            var quality = Feature("PageOutputQuality") ?? Feature("PageResolution");
            var found = new[] { Feature("PageMediaType"), quality, Feature("PageOutputColor"), Feature("PageInputBin") ?? Feature("DocumentInputBin") ?? Feature("JobInputBin") };
            return found.Where(f => f is { Options.Count: > 0 })!;
        }
    }
    public DriverFeature? Feature(string localName) => Features.FirstOrDefault(f => f.LocalName == localName);

    /// <summary>The driver's own paper entry for a size. A nameless custom size can lose borderless printing.</summary>
    public DriverOption? Size(double w, double h)
    {
        double a = Math.Min(w, h), b = Math.Max(w, h); double Off(DriverOption o) => Math.Max(Math.Abs(Math.Min(o.WidthMm, o.HeightMm) - a), Math.Abs(Math.Max(o.WidthMm, o.HeightMm) - b));
        return Feature("PageMediaSize")?.Options.Where(o => o.WidthMm > 0 && Off(o) <= PrinterDriver.SizeToleranceMm).MinBy(Off);
    }

    public static PrinterOptions Parse(string xml)
    {
        var result = new PrinterOptions(); var root = XDocument.Parse(xml).Root!;
        foreach (var f in root.Elements(Psf + "Feature"))
        {
            var options = new List<DriverOption>();
            foreach (var o in f.Elements(Psf + "Option"))
            {
                if (PrinterDriver.Name(o) is not string name) continue;
                double Mm(string p) => double.TryParse(o.Elements(Psf + "ScoredProperty").FirstOrDefault(s => PrinterDriver.Name(s) == (Psk + p).ToString())?.Element(Psf + "Value")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v / 1000 : 0;
                options.Add(new(name, Label(o) ?? XName.Get(name).LocalName, Mm("MediaSizeWidth"), Mm("MediaSizeHeight")));
            }
            if (PrinterDriver.Name(f) is string feature) result.Features.Add(new(feature, Label(f) ?? XName.Get(feature).LocalName, options));
        }
        return result;
        static string? Label(XElement e) => e.Elements(Psf + "Property").FirstOrDefault(p => PrinterDriver.Name(p) == (Psk + "DisplayName").ToString())?.Element(Psf + "Value")?.Value is { Length: > 0 } s ? s.Trim() : null;
    }
}

/// <summary>Reads, edits and applies printer driver settings.</summary>
public static class PrinterDriver
{
    public const double SizeToleranceMm = .7;
    private static readonly XNamespace Psf = PrinterOptions.Psf, Psk = PrinterOptions.Psk;
    private static readonly ConcurrentDictionary<string, Task<PrinterOptions?>> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Some drivers take several seconds to answer, so this always runs off the screen's thread and is kept.</summary>
    public static Task<PrinterOptions?> OptionsFor(string printer) => Cache.GetOrAdd(printer, name =>
    {
        var done = new TaskCompletionSource<PrinterOptions?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { using var server = new LocalPrintServer(); using var queue = server.GetPrintQueue(name); using var reader = new StreamReader(queue.GetPrintCapabilitiesAsXml()); done.SetResult(PrinterOptions.Parse(reader.ReadToEnd())); }
            catch { Cache.TryRemove(name, out _); done.SetResult(null); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); return done.Task;
    });
    internal static void SetOptions(string printer, PrinterOptions options) => Cache[printer] = Task.FromResult<PrinterOptions?>(options);

    /// <summary>Full name of a print schema element. Names are stored as prefix:name, and each driver picks its own prefixes.</summary>
    internal static string? Name(XElement e)
    {
        if (e.Attribute("name")?.Value is not string raw) return null; int colon = raw.IndexOf(':');
        return colon < 0 ? raw : e.GetNamespaceOfPrefix(raw[..colon]) is XNamespace ns ? (ns + raw[(colon + 1)..]).ToString() : null;
    }
    private static string Prefixed(XElement root, string full)
    {
        var name = XName.Get(full); if (name.Namespace == XNamespace.None) return name.LocalName;
        var prefix = root.GetPrefixOfNamespace(name.Namespace);
        if (prefix is null) { int n = 0; do prefix = "sq" + n++; while (root.GetNamespaceOfPrefix(prefix) is not null); root.Add(new XAttribute(XNamespace.Xmlns + prefix, name.Namespace.NamespaceName)); }
        return prefix + ":" + name.LocalName;
    }

    public static string ToXml(PrintTicket ticket) { using var reader = new StreamReader(ticket.GetXmlStream()); return reader.ReadToEnd(); }
    public static PrintTicket FromXml(string xml) => new(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml)));

    /// <summary>The chosen option of every feature in a ticket.</summary>
    public static Dictionary<string, string> Selected(string ticketXml)
    {
        var found = new Dictionary<string, string>();
        foreach (var f in XDocument.Parse(ticketXml).Root!.Elements(Psf + "Feature")) if (Name(f) is string feature && f.Element(Psf + "Option") is XElement o && Name(o) is string option) found[feature] = option;
        return found;
    }
    public static (double W, double H) SizeMm(string ticketXml)
    {
        var option = XDocument.Parse(ticketXml).Root!.Elements(Psf + "Feature").FirstOrDefault(f => Name(f) == (Psk + "PageMediaSize").ToString())?.Element(Psf + "Option");
        double Mm(string p) => double.TryParse(option?.Elements(Psf + "ScoredProperty").FirstOrDefault(s => Name(s) == (Psk + p).ToString())?.Element(Psf + "Value")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v / 1000 : 0;
        return (Mm("MediaSizeWidth"), Mm("MediaSizeHeight"));
    }
    public static string Select(string ticketXml, IEnumerable<PrinterChoice> choices, DriverOption? size = null)
    {
        var doc = XDocument.Parse(ticketXml); var root = doc.Root!;
        foreach (var c in choices) Put(c.Feature, c.Option);
        if (size is not null)
            Put((Psk + "PageMediaSize").ToString(), size.Name).Add(Scored("MediaSizeWidth", Math.Min(size.WidthMm, size.HeightMm)), Scored("MediaSizeHeight", Math.Max(size.WidthMm, size.HeightMm)));
        return doc.ToString(SaveOptions.DisableFormatting);
        XElement Put(string feature, string option)
        {
            root.Elements(Psf + "Feature").Where(f => Name(f) == feature).Remove();
            var o = new XElement(Psf + "Option", new XAttribute("name", Prefixed(root, option))); root.Add(new XElement(Psf + "Feature", new XAttribute("name", Prefixed(root, feature)), o)); return o;
        }
        XElement Scored(string name, double mm) => new(Psf + "ScoredProperty", new XAttribute("name", Prefixed(root, (Psk + name).ToString())), new XElement(Psf + "Value", new XAttribute(XName.Get("type", "http://www.w3.org/2001/XMLSchema-instance"), Prefixed(root, "{http://www.w3.org/2001/XMLSchema}integer")), Math.Round(mm * 1000).ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>
    /// The complete settings for one job: the saved driver data, then the listed choices, then the sheet's own paper and orientation.
    /// Problems name anything the driver changed or refused.
    /// </summary>
    public static (PrintTicket Ticket, List<string> Problems) Build(PrintQueue queue, PrinterOptions? options, PrinterSettings? settings, PrintJob sheet, PrintTicket? start = null)
    {
        var problems = new List<string>(); var ticket = start ?? queue.UserPrintTicket ?? new PrintTicket();
        if (settings?.DriverData is string data)
            try { using var convert = new PrintTicketConverter(queue.Name, PrintTicketConverter.MaxPrintSchemaVersion); ticket = convert.ConvertDevModeToPrintTicket(Convert.FromBase64String(data)); }
            catch { problems.Add("The saved driver settings no longer fit this printer driver. Open the profile and choose them again."); }
        var (w, h) = SizeMm(ToXml(ticket)); bool sameSize = Math.Abs(Math.Min(w, h) - Math.Min(sheet.PaperWidthMm, sheet.PaperHeightMm)) <= SizeToleranceMm && Math.Abs(Math.Max(w, h) - Math.Max(sheet.PaperWidthMm, sheet.PaperHeightMm)) <= SizeToleranceMm;
        // Several driver entries can share one size, for example with and without borders. Keep the one already chosen.
        var size = sameSize ? null : options?.Size(sheet.PaperWidthMm, sheet.PaperHeightMm); if (!sameSize && size is null) sheet.ApplyPaper(ticket);
        ticket.PageOrientation = sheet.Landscape ? PageOrientation.Landscape : PageOrientation.Portrait; ticket.CopyCount = 1; ticket.PageScalingFactor = null;
        var choices = settings?.Choices ?? []; var xml = Select(ToXml(ticket), choices, size);
        if (options?.Features.FirstOrDefault(f => f.LocalName.Contains("Duplex") && f.Options.Any(o => o.Name == (Psk + "OneSided").ToString())) is DriverFeature duplex) xml = Select(xml, [new(duplex.Name, (Psk + "OneSided").ToString(), "")]);
        var final = queue.MergeAndValidatePrintTicket(queue.UserPrintTicket ?? new PrintTicket(), FromXml(xml)).ValidatedPrintTicket; var got = Selected(ToXml(final));
        foreach (var c in choices) if (!got.TryGetValue(c.Feature, out var now) || now != c.Option) problems.Add($"The printer did not accept “{c.Label}”.");
        if (PaperProblem(ToXml(final), sheet) is string paper) problems.Add(paper);
        return (final, problems);
    }
    public static string? PaperProblem(string ticketXml, PrintJob sheet)
    {
        var (w, h) = SizeMm(ticketXml); double a = Math.Min(sheet.PaperWidthMm, sheet.PaperHeightMm), b = Math.Max(sheet.PaperWidthMm, sheet.PaperHeightMm);
        return w <= 0 || Math.Abs(Math.Min(w, h) - a) <= 1 && Math.Abs(Math.Max(w, h) - b) <= 1 ? null : $"With these settings the printer uses {Math.Min(w, h):0.#} × {Math.Max(w, h):0.#} mm paper, not {a:0.#} × {b:0.#} mm. Check the paper size and paper source.";
    }

    public static byte[] ToDevMode(PrintQueue queue, PrintTicket ticket) { using var convert = new PrintTicketConverter(queue.Name, PrintTicketConverter.MaxPrintSchemaVersion); return convert.ConvertPrintTicketToDevMode(ticket, BaseDevModeType.UserDefault); }
    public static PrintTicket FromDevMode(PrintQueue queue, byte[] data) { using var convert = new PrintTicketConverter(queue.Name, PrintTicketConverter.MaxPrintSchemaVersion); return convert.ConvertDevModeToPrintTicket(data); }

    /// <summary>Opens the driver's own settings window. Returns the new settings, or null when it was cancelled.</summary>
    public static byte[]? ShowDriverWindow(IntPtr owner, string printer, byte[] current, bool ask = true)
    {
        if (!OpenPrinter(printer, out var handle, IntPtr.Zero)) throw new System.ComponentModel.Win32Exception();
        IntPtr input = IntPtr.Zero, output = IntPtr.Zero;
        try
        {
            int need = DocumentProperties(owner, handle, printer, IntPtr.Zero, IntPtr.Zero, 0); if (need <= 0) throw new InvalidOperationException("The printer driver did not open its settings.");
            input = Marshal.AllocHGlobal(Math.Max(need, current.Length)); output = Marshal.AllocHGlobal(need); Marshal.Copy(current, 0, input, current.Length);
            const int copy = 2, prompt = 4, modify = 8; int answer = DocumentProperties(owner, handle, printer, output, input, copy | modify | (ask ? prompt : 0));
            if (answer < 0) throw new InvalidOperationException("The printer driver could not open its settings."); if (answer != 1) return null;
            // dmSize and dmDriverExtra give the real length.
            var data = new byte[Math.Min(need, (ushort)Marshal.ReadInt16(output, 68) + (ushort)Marshal.ReadInt16(output, 70))]; Marshal.Copy(output, data, 0, data.Length); return data;
        }
        finally { Marshal.FreeHGlobal(input); Marshal.FreeHGlobal(output); ClosePrinter(handle); }
    }
    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool OpenPrinter(string name, out IntPtr printer, IntPtr defaults);
    [DllImport("winspool.drv")] private static extern bool ClosePrinter(IntPtr printer);
    [DllImport("winspool.drv", EntryPoint = "DocumentPropertiesW", CharSet = CharSet.Unicode, SetLastError = true)] private static extern int DocumentProperties(IntPtr window, IntPtr printer, string name, IntPtr output, IntPtr input, int mode);
}
