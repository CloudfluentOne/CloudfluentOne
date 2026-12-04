using CloudflareOne.Core;
using CloudflareOne_Fluent.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using Windows.Storage;

namespace CloudflareOne_Fluent.ViewModels;

public partial class MainPageViewModel
{
    private WarpRelease? _latestWarpRelease;
    private bool _warpVersionKnown;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanMaintainWarp)), NotifyPropertyChangedFor(nameof(MaintenanceDescription))]
    public partial bool MaintenanceRunning { get; set; }
    [ObservableProperty] public partial bool MaintenanceFeedbackOpen { get; set; }
    [ObservableProperty] public partial int MaintenanceFeedbackTone { get; set; }
    [ObservableProperty] public partial bool WarpInstalled { get; set; }
    [ObservableProperty] public partial bool WarpUpdateAvailable { get; set; }
    [ObservableProperty] public partial string WarpInstalledVersion { get; set; } = "Not installed";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(MaintenanceDescription))]
    public partial string MaintenanceStatus { get; set; } = "Check for the latest stable release from Cloudflare";
    public bool CanMaintainWarp => !MaintenanceRunning && !IsBusy;
    public string MaintenanceDescription => MaintenanceRunning ? MaintenanceStatus : "Check for the latest stable release from Cloudflare";

    public void ReadMaintenanceState()
    {
        _warpVersionKnown = false;
        WarpInstalled = File.Exists(CliPath);
        WarpInstalledVersion = WarpInstalled ? "Installed" : "Not installed";
        WarpUpdateAvailable = false;
        try
        {
            var installed = WarpMaintenance.ReadInstalled();
            WarpInstalled = installed is not null || File.Exists(CliPath);
            WarpInstalledVersion = installed?.Version ?? (WarpInstalled ? "Installed" : "Not installed");
            WarpUpdateAvailable = false;
            if (installed is null) return;
            WarpInstalledVersion = WarpRelease.NormalizeInstalledVersion(installed.Version).ToString();
            _warpVersionKnown = true;
            WarpUpdateAvailable = _latestWarpRelease?.IsNewerThan(installed.Version) == true;
        }
        catch (Exception error)
        {
            MaintenanceStatus = $"Unable to read the installed WARP client: {error.Message}";
            MaintenanceFeedbackTone = 2;
            MaintenanceFeedbackOpen = true;
        }
    }

    public Task CheckWarpUpdatesAsync() => RunMaintenanceAsync(async () =>
    {
        MaintenanceStatus = "Checking Cloudflare for updates…";
        _latestWarpRelease = await WarpMaintenance.CheckLatestAsync(_lifetime.Token);
        ReadMaintenanceState();
        if (WarpInstalled && !_warpVersionKnown)
        {
            MaintenanceStatus = $"Latest stable release: {_latestWarpRelease.Version}. The installed version could not be compared.";
            MaintenanceFeedbackTone = 3;
            return;
        }
        MaintenanceStatus = !WarpInstalled ? $"Version {_latestWarpRelease.Version} is available to install."
            : WarpUpdateAvailable ? $"Version {_latestWarpRelease.Version} is available."
            : $"You have the latest stable release ({_latestWarpRelease.Version}) or newer.";
        MaintenanceFeedbackTone = WarpInstalled && !WarpUpdateAvailable ? 1 : 0;
    });

    public Task InstallWarpAsync() => RunMaintenanceAsync(async () =>
    {
        MaintenanceStatus = "Preparing the latest stable installer…";
        var release = await WarpMaintenance.CheckLatestAsync(_lifetime.Token);
        _latestWarpRelease = release;
        var installed = WarpMaintenance.ReadInstalled();
        if (installed is not null && !release.IsNewerThan(installed.Version))
        {
            ReadMaintenanceState();
            MaintenanceStatus = "The latest stable release or a newer version is already installed.";
            MaintenanceFeedbackTone = 1;
            return;
        }
        MaintenanceStatus = $"Downloading version {release.Version}. Windows Installer will open when it is ready.";
        var result = await WarpMaintenance.InstallAsync(release, ApplicationData.Current.TemporaryFolder.Path, _lifetime.Token);
        ReadMaintenanceState();
        MaintenanceStatus = InstallerResult(result);
        MaintenanceFeedbackTone = result == 0 ? 1 : result == 3010 ? 3 : 0;
        if (result is 0 or 3010 && WarpInstalled) await RefreshCommand.ExecuteAsync(null);
    });

    public Task UninstallWarpAsync() => RunMaintenanceAsync(async () =>
    {
        var installed = WarpMaintenance.ReadInstalled() ?? throw new InvalidOperationException("The WARP Windows Installer registration is missing. Use Windows Settings > Apps > Installed apps to manage this installation.");
        MaintenanceStatus = "Waiting for Windows Installer…";
        var result = await WarpMaintenance.UninstallAsync(installed.ProductCode);
        ReadMaintenanceState();
        MaintenanceStatus = InstallerResult(result);
        MaintenanceFeedbackTone = result == 0 ? 1 : result == 3010 ? 3 : 0;
    });

    private static string InstallerResult(int code) => code switch
    {
        0 => "Windows Installer completed. The installed version is shown above.",
        1602 => "Windows Installer was canceled. The installed version is shown above.",
        3010 => "Windows Installer completed. Restart Windows to finish.",
        _ => throw new InvalidOperationException($"Windows Installer exited with code {code}. Check its message and your organization's installation policy.")
    };

    private async Task RunMaintenanceAsync(Func<Task> action)
    {
        if (!CanMaintainWarp) return;
        MaintenanceFeedbackOpen = false;
        MaintenanceFeedbackTone = 0;
        MaintenanceRunning = true;
        try { await action(); }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception error)
        {
            MaintenanceStatus = $"Unable to complete this action: {error.Message}";
            MaintenanceFeedbackTone = 2;
        }
        finally
        {
            MaintenanceRunning = false;
            if (!_lifetime.IsCancellationRequested) MaintenanceFeedbackOpen = true;
        }
    }
}
