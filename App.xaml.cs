using System.Configuration;
using System.Data;
using System.Windows;
using SnapQuestPhotoPrint.Core;

namespace SnapQuestPhotoPrint;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        var verify = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--verify-geometry", StringComparison.OrdinalIgnoreCase));
        if (verify is not null)
        {
            var report = GeometryChecks.Run();
            var outPath = Environment.GetCommandLineArgs().SkipWhile(a => a != verify).Skip(1).FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(outPath)) File.WriteAllText(outPath, System.Text.Json.JsonSerializer.Serialize(report, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            Environment.ExitCode = report.All(r => r.Passed) ? 0 : 1; Shutdown(); return;
        }
        if (Environment.GetCommandLineArgs().Any(a => a.Equals("--verify-export", StringComparison.OrdinalIgnoreCase)))
        {
            var args=Environment.GetCommandLineArgs(); int ix=Array.FindIndex(args,a=>a.Equals("--verify-export",StringComparison.OrdinalIgnoreCase));
            var dir=ix>=0&&ix+1<args.Length?args[ix+1]:Path.Combine(Environment.CurrentDirectory,"outputs"); Directory.CreateDirectory(dir);
            var report=ExportChecks.Run(dir,AppContext.BaseDirectory); var reportPath=Path.Combine(dir,"export-checks.json"); File.WriteAllText(reportPath,System.Text.Json.JsonSerializer.Serialize(report,new System.Text.Json.JsonSerializerOptions{WriteIndented=true}));
            Environment.ExitCode=report.All(r=>r.Passed)?0:1; Shutdown(); return;
        }
        var uiArgs = Environment.GetCommandLineArgs(); int ui = Array.FindIndex(uiArgs, a => a.Equals("--verify-ui", StringComparison.OrdinalIgnoreCase));
        if (ui >= 0)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var dir = ui + 1 < uiArgs.Length ? uiArgs[ui + 1] : Path.Combine(Environment.CurrentDirectory, "outputs"); Directory.CreateDirectory(dir);
            var report = UiChecks.Run(dir, AppContext.BaseDirectory);
            File.WriteAllText(Path.Combine(dir, "ui-checks.json"), System.Text.Json.JsonSerializer.Serialize(report, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            Environment.ExitCode = report.All(r => r.Passed) ? 0 : 1; Shutdown(); return;
        }
        int probe = Array.FindIndex(uiArgs, a => a.Equals("--verify-printers", StringComparison.OrdinalIgnoreCase));
        if (probe >= 0 && probe + 1 < uiArgs.Length)
        {
            File.WriteAllText(uiArgs[probe + 1], System.Text.Json.JsonSerializer.Serialize(PrinterProbe.Run(probe + 2 < uiArgs.Length ? uiArgs[probe + 2] : null), new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping })); Shutdown(); return;
        }
        base.OnStartup(e);
        var window = new MainWindow(); MainWindow = window; window.Show();
    }
}

