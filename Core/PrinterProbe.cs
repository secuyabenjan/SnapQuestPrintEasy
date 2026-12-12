using System.Printing;

namespace SnapQuestPhotoPrint.Core;

/// <summary>Asks every installed driver to accept photo settings, without printing. Run with --verify-printers; results depend on the PC.</summary>
public static class PrinterProbe
{
    public static List<GeometryCheck> Run(string? only = null)
    {
        var checks = new List<GeometryCheck>(); using var server = new LocalPrintServer();
        foreach (var queue in server.GetPrintQueues())
        {
            if (only is not null && !queue.Name.Contains(only, StringComparison.OrdinalIgnoreCase)) continue;
            var timer = System.Diagnostics.Stopwatch.StartNew(); var options = PrinterDriver.OptionsFor(queue.Name).GetAwaiter().GetResult(); long ms = timer.ElapsedMilliseconds;
            if (options is null) { checks.Add(new(queue.Name, false, "Options could not be read")); continue; }
            foreach (var (name, w, h, side) in new[] { ("A4", 210d, 297d, false), ("4 × 6", 101.6, 152.4, true) })
            {
                var sheet = new PrintJob(); sheet.SetPaper(new(name, w, h), side); if (options.Size(w, h) is not DriverOption size) continue; var log = new List<string> { $"options {ms} ms", $"paper “{size.Label}”" }; bool ok = true; timer.Restart();
                try
                {
                    foreach (var f in options.Shown.Append(options.Feature("PageBorderless")).OfType<DriverFeature>()) foreach (var o in f.Options)
                    {
                        // Once as plain choices, once again after a trip through the driver's own data format.
                        var s = new PrinterSettings(); s.Set(new(f.Name, o.Name, o.Label)); var (ticket, problems) = PrinterDriver.Build(queue, options, s, sheet);
                        var back = new PrinterSettings { DriverData = Convert.ToBase64String(PrinterDriver.ToDevMode(queue, ticket)) }; var xml = PrinterDriver.ToXml(PrinterDriver.Build(queue, options, back, sheet).Ticket);
                        bool kept = PrinterDriver.Selected(xml).TryGetValue(f.Name, out var now) && now == o.Name; var (tw, th) = PrinterDriver.SizeMm(xml); bool paper = Math.Abs(Math.Min(tw, th) - w) < .7 && Math.Abs(Math.Max(tw, th) - h) < .7;
                        ok &= paper || problems.Count > 0; log.Add($"{f.Label}={o.Label}:{(problems.Count > 0 ? " REFUSED" : "")}{(kept ? "" : " LOST in driver data")}{(paper ? "" : $" PAPER {tw}x{th}")}");
                    }
                    // The driver window's own data path, without opening the window.
                    var last = options.Shown.First().Options[^1]; var pick = new PrinterSettings(); pick.Set(new(options.Shown.First().Name, last.Name, last.Label));
                    var raw = PrinterDriver.ShowDriverWindow(IntPtr.Zero, queue.Name, PrinterDriver.ToDevMode(queue, PrinterDriver.Build(queue, options, pick, sheet).Ticket), false)!;
                    var read = PrinterDriver.ToXml(PrinterDriver.FromDevMode(queue, raw)); bool same = PrinterDriver.Selected(read)[options.Shown.First().Name] == last.Name && PrinterDriver.PaperProblem(read, sheet) is null; ok &= same; log.Add($"driver data {raw.Length} bytes {(same ? "kept" : "LOST")} “{last.Label}”");
                }
                catch (Exception ex) { ok = false; log.Add(ex.Message); }
                log.Add($"all options {timer.ElapsedMilliseconds} ms"); checks.Add(new($"{queue.Name} · {name}{(side ? " landscape" : "")}", ok, string.Join(" | ", log)));
            }
        }
        return checks;
    }
}
