using CloudflareOne.Core;
using CloudflareOne_Fluent.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Windows.System;

namespace CloudflareOne_Fluent.ViewModels;

public partial class MainPageViewModel
{
    private readonly PauseSchedule _pause = new();
    [ObservableProperty] public partial bool IsPaused { get; set; }
    [ObservableProperty] public partial string PauseDescription { get; set; } = "";
    [ObservableProperty] public partial bool HasCaptivePortal { get; set; }
    public bool CanPause => CanControl && IsConnected;

    [RelayCommand]
    private async Task PauseWarpAsync(string minutes)
    {
        if (minutes is not ("15" or "60")) return;
        await RunAsync(async () =>
        {
            if (!CanControlPause()) throw new InvalidOperationException("Connect WARP and allow connection switching before pausing.");
            await _client.SetConnectedAsync(false, _lifetime.Token);
            var status = await _client.ReadStatusAsync(_lifetime.Token);
            if (status.IsConnected) throw new InvalidOperationException("WARP has not disconnected. The pause timer was not started.");
            _pause.Start(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(int.Parse(minutes, System.Globalization.CultureInfo.InvariantCulture)));
            UpdatePauseState();
            ApplyStatus(status);
            Notice = PauseDescription;
        });
    }

    private bool CanControlPause() => ServiceAvailable && HasRegistration && IsConnected && _snapshot is not null && !_snapshot.Settings.SwitchLocked && !IsTransitioning;

    private void UpdatePauseState()
    {
        IsPaused = _pause.IsActive;
        PauseDescription = _pause.Until is { } until
            ? $"Paused until {until.LocalDateTime:t}. Keep Cloudfluent One running to reconnect automatically."
            : "";
        OnPropertyChanged(nameof(ConnectionTitle));
        OnPropertyChanged(nameof(ConnectionDescription));
        OnPropertyChanged(nameof(ConnectionAction));
        OnPropertyChanged(nameof(TrayTooltip));
    }

    private void CancelPause()
    {
        if (!_pause.IsActive) return;
        _pause.Cancel();
        UpdatePauseState();
    }

    [RelayCommand]
    private void StayDisconnected() => CancelPause();

    public async Task ResumePauseIfDueAsync()
    {
        if (!_pause.IsDue(DateTimeOffset.UtcNow) || IsBusy || IsTransitioning) return;
        await RunAsync(async () =>
        {
            if (!_pause.IsDue(DateTimeOffset.UtcNow)) return;
            CancelPause();
            var snapshot = await _client.ReadSnapshotAsync(_lifetime.Token, includeTrustedNetworks: false);
            if (!snapshot.Status.IsConnected)
            {
                if (snapshot.Settings.SwitchLocked) throw new InvalidOperationException("WARP policy no longer allows automatic reconnection. Open the app to review its status.");
                await _client.SetConnectedAsync(true, _lifetime.Token);
            }
            ApplyStatus(await _client.ReadStatusAsync(_lifetime.Token));
            Notice = "Pause ended. WARP was asked to reconnect.";
        });
    }

    [RelayCommand]
    private async Task CaptivePortalSignInAsync()
    {
        await RunAsync(async () =>
        {
            var wasConnected = IsConnected || IsTransitioning;
            if (wasConnected && (_snapshot?.Settings.SwitchLocked != false || !ServiceAvailable))
                throw new InvalidOperationException("Your WARP policy does not allow disconnecting for network sign-in.");
            if (wasConnected)
            {
                await _client.SetConnectedAsync(false, _lifetime.Token);
                var status = await _client.ReadStatusAsync(_lifetime.Token);
                if (status.IsConnected) throw new InvalidOperationException("WARP has not disconnected. Try network sign-in again after it disconnects.");
                _pause.Start(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(15));
                UpdatePauseState();
                ApplyStatus(status);
            }
            if (!await Launcher.LaunchUriAsync(new Uri("http://www.msftconnecttest.com/redirect")))
                throw new InvalidOperationException("Windows could not open the network sign-in page. Open your browser and try an HTTP page.");
            Notice = IsPaused ? "Complete sign-in in your browser, then select Resume now. WARP will also try again when the pause ends." : "Complete network sign-in in your browser, then connect WARP when you are ready.";
        });
    }

    public async Task RestartWarpServiceAsync()
    {
        await RunAsync(async () =>
        {
            await StopDnsLoggingAsync();
            if (DnsLogging) throw new InvalidOperationException("Stop DNS logging before restarting the WARP service.");
            await WarpServiceMaintenance.RestartAsync();
            await ReadAllAsync();
            Notice = "WARP service restarted. Check the connection status.";
        });
    }

}
