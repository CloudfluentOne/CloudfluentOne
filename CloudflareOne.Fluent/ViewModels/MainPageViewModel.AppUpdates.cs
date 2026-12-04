using System.Diagnostics;
using System.Net.Http;
using CloudflareOne.Core;
using CloudflareOne_Fluent.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CloudflareOne_Fluent.ViewModels;

public partial class MainPageViewModel
{
    private DateTimeOffset _lastAppUpdateCheck;
    private bool _appUpdateChecking;
    private AppRelease? _appRelease;
    private Version? _dismissedAppRelease;
    [ObservableProperty] public partial bool AppUpdateInfoOpen { get; set; }
    [ObservableProperty] public partial string AppUpdateMessage { get; set; } = "";
    public Uri? AppReleaseUri => _appRelease?.ReleaseUri;

    public async Task CheckAppUpdatesAsync()
    {
        if (!IsMainWindowVisible || !AppUpdateService.IsConfigured || _appUpdateChecking
            || DateTimeOffset.UtcNow - _lastAppUpdateCheck < TimeSpan.FromHours(6)) return;
        _appUpdateChecking = true;
        _lastAppUpdateCheck = DateTimeOffset.UtcNow;
        try
        {
            var release = await AppUpdateService.CheckLatestAsync(_lifetime.Token);
            if (release is null || !System.Version.TryParse(AppVersion, out var installed) || !release.IsNewerThan(installed))
            {
                _appRelease = null;
                AppUpdateInfoOpen = false;
                return;
            }
            _appRelease = release;
            AppUpdateMessage = $"Version {release.Version} is available. View the release page to update Cloudfluent One.";
            AppUpdateInfoOpen = release.Version != _dismissedAppRelease;
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or IOException or System.Text.Json.JsonException or FormatException)
        {
            Trace.TraceWarning($"App update check failed: {error.GetType().Name}");
        }
        finally { _appUpdateChecking = false; }
    }

    public void DismissAppUpdate()
    {
        _dismissedAppRelease = _appRelease?.Version;
        AppUpdateInfoOpen = false;
    }
}
