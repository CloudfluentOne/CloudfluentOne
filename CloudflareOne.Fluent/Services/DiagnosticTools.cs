using System.Diagnostics;
using CloudflareOne.Core;

namespace CloudflareOne_Fluent.Services;

public static class DiagnosticTools
{
    public static async Task<string> CollectAsync(string cliPath, string folder, bool captivePortal, CancellationToken token)
    {
        if (!Directory.Exists(folder)) throw new ArgumentException("Choose an existing output folder.");
        var executable = Path.Combine(Path.GetDirectoryName(cliPath)!, "warp-diag.exe");
        if (!File.Exists(executable)) throw new FileNotFoundException("Cloudflare's diagnostic tool is not installed.");
        using var process = new Process { StartInfo = new(executable) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true } };
        process.StartInfo.ArgumentList.Add("--no-ansi");
        process.StartInfo.ArgumentList.Add("--output"); process.StartInfo.ArgumentList.Add(folder);
        if (captivePortal) process.StartInfo.ArgumentList.Add("captive-portal");
        var before = Directory.GetFiles(folder, "warp-debugging-info-*.zip").ToHashSet(StringComparer.OrdinalIgnoreCase);
        process.Start();
        var output = process.StandardOutput.ReadToEndAsync(); var error = process.StandardError.ReadToEndAsync();
        try { await process.WaitForExitAsync(token); }
        catch (OperationCanceledException) { if (!process.HasExited) process.Kill(entireProcessTree: true); await process.WaitForExitAsync(CancellationToken.None); throw; }
        var stdout = await output; var stderr = await error;
        if (process.ExitCode != 0) throw new WarpException("DiagnosticToolFailed", string.IsNullOrWhiteSpace(stderr) ? $"Cloudflare's diagnostic tool exited with code {process.ExitCode}. {stdout}" : stderr);
        var files = Directory.GetFiles(folder, "warp-debugging-info-*.zip").Where(path => !before.Contains(path)).ToArray();
        if (files.Length == 0) throw new WarpException("DiagnosticOutputMissing", "The tool exited successfully, but no new diagnostic ZIP was found in the selected folder.");
        return string.Join(Environment.NewLine, files);
    }
}
