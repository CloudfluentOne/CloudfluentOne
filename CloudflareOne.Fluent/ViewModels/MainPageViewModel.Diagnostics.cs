using System.Text.Json;
using CloudflareOne.Core;
using CloudflareOne_Fluent.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CloudflareOne_Fluent.ViewModels;

public partial class MainPageViewModel
{
    public event EventHandler? DiagnosticsSampled;
    private CancellationTokenSource? _diagnosticJob;
    [ObservableProperty] public partial bool DiagnosticToolRunning { get; set; }
    [ObservableProperty] public partial string DiagnosticToolStatus { get; set; } = "No diagnostic tool is running.";
    [ObservableProperty] public partial string DiagnosticToolResult { get; set; } = "";

    public async Task RunDiagnosticToolAsync(string kind, string? folder = null)
    {
        if (DiagnosticToolRunning) return;
        _diagnosticJob = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _diagnosticJob.CancelAfter(TimeSpan.FromMinutes(10));
        DiagnosticToolRunning = true; DiagnosticToolResult = "";
        DiagnosticToolStatus = kind == "speed" ? "Measuring tunnel and default-interface speed…" : "Collecting diagnostic files…";
        try
        {
            if (kind == "speed")
            {
                if (!IsConnected) throw new InvalidOperationException("Connect WARP before comparing tunnel and default-interface speeds.");
                var runner = new WarpCommandRunner(CliPath, TimeSpan.FromMinutes(8));
                var result = await runner.RunAsync(["debug", "speed-test"], _diagnosticJob.Token);
                if (result.ExitCode != 0) throw new WarpException("SpeedTestFailed", result.Error);
                using var json = JsonDocument.Parse(result.Output);
                if (json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("error", out var error)) throw new WarpException("SpeedTestFailed", error.ToString());
                DiagnosticToolResult = FormatFeature(json.RootElement);
            }
            else if (kind is "bundle" or "portal")
                DiagnosticToolResult = await DiagnosticTools.CollectAsync(CliPath, folder ?? throw new ArgumentException("Choose an output folder."), kind == "portal", _diagnosticJob.Token);
            else throw new ArgumentException("Choose a supported diagnostic tool.");
            DiagnosticToolStatus = "Completed.";
        }
        catch (OperationCanceledException) { DiagnosticToolStatus = "Stopped. Any files already written remain in the output folder."; }
        catch (Exception error) { DiagnosticToolStatus = "Could not complete the diagnostic tool."; DiagnosticToolResult = error.Message; ShowError(error, serviceRead: false); }
        finally { DiagnosticToolRunning = false; _diagnosticJob.Dispose(); _diagnosticJob = null; }
    }
    public void CancelDiagnosticTool() => _diagnosticJob?.Cancel();
    public void DismissServiceIssue() { HasServiceIssue = false; ServiceIssue = "No unresolved errors recorded."; }
}
