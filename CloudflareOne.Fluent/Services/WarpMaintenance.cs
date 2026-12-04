using System.Diagnostics;
using System.Net.Http;
using System.Runtime.InteropServices;
using CloudflareOne.Core;
using Microsoft.Win32;

namespace CloudflareOne_Fluent.Services;

public sealed record WarpInstallation(string Version, Guid ProductCode);

public static class WarpMaintenance
{
    public static WarpInstallation? ReadInstalled()
    {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var uninstall = machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            if (uninstall is null) continue;
            foreach (var name in uninstall.GetSubKeyNames())
            {
                using var entry = uninstall.OpenSubKey(name);
                if (entry?.GetValue("DisplayName") is not string displayName
                    || displayName is not ("Cloudflare WARP" or "Cloudflare One Client")
                    || entry.GetValue("Publisher") is not string publisher || !publisher.StartsWith("Cloudflare", StringComparison.Ordinal)
                    || entry.GetValue("WindowsInstaller") is not int installer || installer != 1
                    || !Guid.TryParse(name, out var product)) continue;
                return new(entry.GetValue("DisplayVersion") as string ?? "Unknown", product);
            }
        }
        return null;
    }

    public static async Task<WarpRelease> CheckLatestAsync(CancellationToken token)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        using var request = new HttpRequestMessage(HttpMethod.Head, WarpRelease.StableDownloadUri);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        return WarpRelease.FromDownloadUri(response.RequestMessage!.RequestUri!);
    }

    public static async Task<int> InstallAsync(WarpRelease release, string temporaryFolder, CancellationToken token)
    {
        _ = WarpRelease.FromDownloadUri(release.DownloadUri);
        var folder = Path.Combine(temporaryFolder, "WarpInstaller", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "Cloudflare_WARP.msi");
        try
        {
            using (var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) })
            using (var response = await client.GetAsync(release.DownloadUri, HttpCompletionOption.ResponseHeadersRead, token))
            {
                response.EnsureSuccessStatusCode();
                _ = WarpRelease.FromDownloadUri(response.RequestMessage!.RequestUri!);
                await using var source = await response.Content.ReadAsStreamAsync(token);
                await using var destination = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
                await source.CopyToAsync(destination, token);
            }
            await Task.Run(() => VerifyInstallerSignature(path), token);
            token.ThrowIfCancellationRequested();
            return await RunInstallerAsync("/i", path);
        }
        finally
        {
            try { File.Delete(path); Directory.Delete(folder); }
            catch (IOException error) { Trace.TraceWarning($"WARP installer temporary-file cleanup failed: {error.Message}"); }
            catch (UnauthorizedAccessException error) { Trace.TraceWarning($"WARP installer temporary-file cleanup failed: {error.Message}"); }
        }
    }

    public static Task<int> UninstallAsync(Guid productCode)
    {
        if (productCode == Guid.Empty) throw new ArgumentException("The WARP installer registration is missing.");
        return RunInstallerAsync("/x", productCode.ToString("B"));
    }

    private static async Task<int> RunInstallerAsync(string operation, string target)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "msiexec.exe")) { UseShellExecute = true };
        start.ArgumentList.Add(operation);
        start.ArgumentList.Add(target);
        start.ArgumentList.Add("/norestart");
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Windows Installer could not be opened.");
        await process.WaitForExitAsync();
        return process.ExitCode;
    }

    internal static unsafe void VerifyInstallerSignature(string path)
    {
        fixed (char* filePath = path)
        {
            var file = new TrustFile { Size = (uint)sizeof(TrustFile), Path = filePath };
            var data = new TrustData { Size = (uint)sizeof(TrustData), UiChoice = 2, RevocationChecks = 1, UnionChoice = 1, File = &file };
            var action = new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
            var result = WinVerifyTrust(-1, &action, &data);
            if (result != 0) throw new InvalidOperationException($"Windows could not verify the WARP installer's signature (0x{result:X8}). The installer was not opened.");
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct TrustFile { public uint Size; public char* Path; public nint Handle; public nint KnownSubject; }
    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct TrustData
    {
        public uint Size; public nint Policy; public nint Sip; public uint UiChoice; public uint RevocationChecks;
        public uint UnionChoice; public TrustFile* File; public uint StateAction; public nint State; public nint Url;
        public uint ProviderFlags; public uint UiContext; public nint SignatureSettings;
    }
    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern unsafe int WinVerifyTrust(nint window, Guid* action, TrustData* data);
}
