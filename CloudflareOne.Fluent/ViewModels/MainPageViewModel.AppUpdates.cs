using System.Diagnostics;
using System.Net.Http;
using CloudflareOne.Core;
using CloudflareOne_Fluent.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CloudflareOne_Fluent.ViewModels;

public partial class MainPageViewModel
{
    private DateTimeOffset _lastAppUpdateCheck;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(AppUpdateDescription))]
    public partial bool AppUpdateChecking { get; set; }
    [ObservableProperty]
    public partial string AppUpdateStatus { get; set; } = "Check GitHub for a newer stable Cloudfluent One release";
    [ObservableProperty] public partial bool AppUpdateFeedbackOpen { get; set; }
    [ObservableProperty] public partial int AppUpdateFeedbackTone { get; set; }
    public string AppUpdateDescription => AppUpdateChecking ? "Checking for updates…" : "Check GitHub for a newer stable Cloudfluent One release";
    private AppRelease? _appRelease;
    private Version? _dismissedAppRelease;
    [ObservableProperty] public partial bool AppUpdateInfoOpen { get; set; }
    [ObservableProperty] public partial string AppUpdateMessage { get; set; } = "";
    public Uri? AppReleaseUri => _appRelease?.ReleaseUri;

    public async Task CheckAppUpdatesAsync(bool manual = false)
    {
        if (!IsMainWindowVisible || !AppUpdateService.IsConfigured || AppUpdateChecking
            || (!manual && DateTimeOffset.UtcNow - _lastAppUpdateCheck < TimeSpan.FromHours(6))) return;
        AppUpdateChecking = true;
        if (manual) AppUpdateFeedbackOpen = false;
        AppUpdateFeedbackTone = 0;
        AppUpdateStatus = "Checking for updates…";
        _lastAppUpdateCheck = DateTimeOffset.UtcNow;
        try
        {
            var release = await AppUpdateService.CheckLatestAsync(_lifetime.Token);
            if (release is null)
            {
                _appRelease = null;
                AppUpdateInfoOpen = false;
                AppUpdateStatus = "No stable releases have been published yet.";
                AppUpdateFeedbackTone = 1;
                return;
            }
            if (!System.Version.TryParse(AppVersion, out var installed)) throw new FormatException("The installed app version could not be read.");
            if (!release.IsNewerThan(installed))
            {
                _appRelease = null;
                AppUpdateInfoOpen = false;
                AppUpdateStatus = $"You have the latest stable release ({release.Version}) or newer.";
                AppUpdateFeedbackTone = 1;
                return;
            }
            _appRelease = release;
            AppUpdateMessage = $"Version {release.Version} is available. View the release page to update Cloudfluent One.";
            AppUpdateStatus = AppUpdateMessage;
            AppUpdateInfoOpen = manual || release.Version != _dismissedAppRelease;
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or IOException or System.Text.Json.JsonException or FormatException)
        {
            Trace.TraceWarning($"App update check failed: {error.GetType().Name}");
            AppUpdateStatus = "Could not check for updates. Try again later or open GitHub releases.";
            AppUpdateFeedbackTone = 2;
        }
        finally
        {
            AppUpdateChecking = false;
            if (manual && !_lifetime.IsCancellationRequested) AppUpdateFeedbackOpen = true;
        }
    }

    public void DismissAppUpdate()
    {
        _dismissedAppRelease = _appRelease?.Version;
        AppUpdateInfoOpen = false;
    }
}
