using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace CloudflareOne_Fluent.Services;

internal static class WarpServiceMaintenance
{
    internal const string RestartScript = """
        $ErrorActionPreference = 'Stop'
        try {
            $warpService = Get-Service -Name 'CloudflareWARP' -ErrorAction Stop
            if ($warpService.Status -ne 'Stopped') {
                $warpService.Stop()
                $warpService.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(30))
            }
            $warpService.Start()
            $warpService.WaitForStatus('Running', [TimeSpan]::FromSeconds(30))
            exit 0
        } catch { exit 1 }
        """;

    internal static async Task RestartAsync()
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe"))
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden
        };
        foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(RestartScript)) }) start.ArgumentList.Add(argument);
        try
        {
            using var process = Process.Start(start) ?? throw new InvalidOperationException("Windows could not start service maintenance.");
            await process.WaitForExitAsync();
            if (process.ExitCode != 0) throw new InvalidOperationException("Windows could not restart the Cloudflare WARP service. Check its status in Services or contact your administrator.");
        }
        catch (Win32Exception error) when (error.NativeErrorCode == 1223)
        {
            throw new InvalidOperationException("Service restart was cancelled at the Windows administrator prompt.", error);
        }
    }
}
