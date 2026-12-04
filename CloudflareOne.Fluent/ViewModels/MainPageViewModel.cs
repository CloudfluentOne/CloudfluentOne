using System.Collections.ObjectModel;
using System.ComponentModel;
using CloudflareOne.Core;
using CloudflareOne_Fluent.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Windows.ApplicationModel;
using Windows.ApplicationModel.DataTransfer;
using Microsoft.Windows.Storage;

namespace CloudflareOne_Fluent.ViewModels;

public partial record ModeOption(string Value, string Label);
public record RouteEdit(RouteEntry Original, string Kind, string Value);

public partial class MainPageViewModel : ObservableObject, IDisposable
{
    private readonly WarpClient _client;
    private readonly SystemDiagnosticsReader _systemReader = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _lifetime = new();
    private readonly ApplicationDataContainer _preferences = AppEnvironment.Data.LocalSettings;
    private WarpSnapshot? _snapshot;
    private StartupTask? _startupTask;
    private string _statusKey = "";
    private long? _prevRxBytes;
    private long? _prevTxBytes;
    private DateTime _prevStatsAt;

    public bool IsDiagnosticsActive { get; set; }
    [ObservableProperty] public partial bool IsMainWindowVisible { get; set; } = true;
    public bool RouteEditSucceeded { get; private set; }
    public event Action<WarpStatus, string?>? ConnectionStatusChanged;
    public event Action<string, bool>? OperationFailed;

    public string CliPath { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Cloudflare", "Cloudflare WARP", "warp-cli.exe");
    public IReadOnlyList<ModeOption> Modes { get; } = new List<ModeOption> {
        new("warp+doh", "WARP + DNS over HTTPS"), new("doh", "DNS only - HTTPS"),
        new("dot", "DNS only - TLS"), new("proxy", "Local SOCKS5 proxy"),
        new("warp", "WARP + standard DNS"), new("warp+dot", "WARP + DNS over TLS"), new("tunnel_only", "Traffic only") };
    public IReadOnlyList<string> Protocols { get; } = new List<string> { "Automatic", "MASQUE", "WireGuard" };
    public IReadOnlyList<string> RouteKinds { get; } = new List<string> { "Domain", "IP range" };
    public ObservableCollection<string> TrustedSsids { get; } = [];
    public ObservableCollection<RouteEntry> Routes { get; } = [];
    public ObservableCollection<FallbackDomainEntry> FallbackDomains { get; } = [];
    public ObservableCollection<ProcessUsageItem> TopCpuApps { get; } = [];
    public ObservableCollection<ProcessUsageItem> TopMemoryApps { get; } = [];

    [ObservableProperty] public partial string Status { get; set; } = "Checking";
    [ObservableProperty] public partial string StatusDescription { get; set; } = "Reading the WARP service…";
    [ObservableProperty] public partial WarpConnectionFailure? ConnectionFailure { get; set; }
    [ObservableProperty] public partial string StatusHeadline { get; set; } = "Checking";
    [ObservableProperty] public partial string StatusSinceText { get; set; } = "Checking…";
    [ObservableProperty] public partial bool IsConnected { get; set; }
    [ObservableProperty] public partial bool IsTransitioning { get; set; }
    [ObservableProperty] public partial double ConnectionProgress { get; set; } = double.NaN;
    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial bool ServiceAvailable { get; set; }
    [ObservableProperty] public partial bool ErrorVisible { get; set; }
    [ObservableProperty] public partial string ErrorMessage { get; set; } = "";
    [ObservableProperty] public partial string ErrorCode { get; set; } = "";
    [ObservableProperty] public partial string Notice { get; set; } = "";
    [ObservableProperty] public partial string CurrentMode { get; set; } = "—";
    [ObservableProperty] public partial string CurrentProtocol { get; set; } = "—";
    [ObservableProperty] public partial string LastChecked { get; set; } = "Not checked yet";
    [ObservableProperty] public partial string TunnelLatency { get; set; } = "—";
    [ObservableProperty] public partial string TunnelLoss { get; set; } = "—";
    [ObservableProperty] public partial string TunnelTrafficIn { get; set; } = "0 Mb/s";
    [ObservableProperty] public partial string TunnelTrafficOut { get; set; } = "0 Mb/s";
    [ObservableProperty] public partial int TunnelMetricTone { get; set; }
    [ObservableProperty] public partial double CpuPercent { get; set; }
    [ObservableProperty] public partial string CpuPercentText { get; set; } = "0%";
    [ObservableProperty] public partial int CpuTone { get; set; } = 1;
    [ObservableProperty] public partial double MemoryPercent { get; set; }
    [ObservableProperty] public partial string MemoryPercentText { get; set; } = "0%";
    [ObservableProperty] public partial int MemoryTone { get; set; } = 1;
    [ObservableProperty] public partial string SystemHardwareSummary { get; set; } = "Reading device metrics…";
    [ObservableProperty] public partial string DevicePathCpu { get; set; } = "CPU 0%";
    [ObservableProperty] public partial string DevicePathMemory { get; set; } = "Memory 0%";
    [ObservableProperty] public partial string CloudflarePathStatus { get; set; } = "Offline";
    [ObservableProperty] public partial string BatterySummary { get; set; } = "—";
    [ObservableProperty] public partial string DiskSummary { get; set; } = "—";
    [ObservableProperty] public partial ModeOption? SelectedMode { get; set; }
    [ObservableProperty] public partial string SelectedProtocol { get; set; } = "Automatic";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanApplyProxyPort))] public partial double ProxyPort { get; set; } = double.NaN;
    [ObservableProperty] public partial string NewSsid { get; set; } = "";
    [ObservableProperty] public partial string? SelectedSsid { get; set; }
    [ObservableProperty] public partial string TrustedSummary { get; set; } = "No Wi-Fi networks configured";
    [ObservableProperty] public partial string RouteKind { get; set; } = "Domain";
    [ObservableProperty] public partial string NewRoute { get; set; } = "";
    [ObservableProperty] public partial RouteEntry? SelectedRoute { get; set; }
    [ObservableProperty] public partial string RouteSummary { get; set; } = "Routes configured in WARP";
    [ObservableProperty] public partial string NewFallbackDomain { get; set; } = "";
    [ObservableProperty] public partial FallbackDomainEntry? SelectedFallbackDomain { get; set; }
    [ObservableProperty] public partial string FallbackSummary { get; set; } = "Domains resolved via local DNS";
    [ObservableProperty] public partial string NetworkInterfaceSummary { get; set; } = "—";
    [ObservableProperty] public partial string CurrentWifiSsid { get; set; } = "";
    [ObservableProperty] public partial string NetworkIpAddress { get; set; } = "—";
    [ObservableProperty] public partial string NetworkGateway { get; set; } = "—";
    [ObservableProperty] public partial string NetworkDnsSummary { get; set; } = "—";
    [ObservableProperty] public partial string CaptivePortalStatus { get; set; } = "—";
    [ObservableProperty] public partial bool DisableOnWifi { get; set; }
    [ObservableProperty] public partial bool DisableOnEthernet { get; set; }
    [ObservableProperty] public partial string StartupStatus { get; set; } = "Checking startup availability…";
    [ObservableProperty] public partial bool StartupEnabled { get; set; }
    [ObservableProperty] public partial bool StartupAvailable { get; set; }
    [ObservableProperty] public partial bool CloseToTray { get; set; }
    [ObservableProperty] public partial bool DisconnectOnQuit { get; set; }
    [ObservableProperty] public partial int ThemeIndex { get; set; }

    public bool CanControl => !IsBusy && ServiceAvailable && HasRegistration && _snapshot is not null && !_snapshot.Settings.SwitchLocked && !IsTransitioning;
    public bool CanConfigure => !IsBusy && ServiceAvailable && _snapshot is not null && HasRegistration && !IsOrganization;
    public bool CanChangeMode => !IsBusy && ServiceAvailable && _snapshot is not null && _snapshot.ModeSwitchAllowed;
    public bool CanApplyProxyPort => CanConfigure && double.IsFinite(ProxyPort) && ProxyPort == Math.Truncate(ProxyPort) && ProxyPort is >= 1 and <= 65535;
    public bool HasConnectionFailure => ConnectionFailure is not null;
    public string ConnectionTitle => IsPaused ? "Paused" : HasConnectionFailure ? "Unable to connect" : Status;
    public string ConnectionDescription => IsPaused ? PauseDescription : ConnectionFailure?.Summary ?? StatusDescription;
    public string ConnectionAction => IsPaused ? "Resume now" : HasConnectionFailure ? "Retry connection" : IsConnected ? "Disconnect" : "Connect";
    public string TrayTooltip => $"Cloudfluent One: {(IsPaused ? "Paused" : Status)}";
    public string PolicyMessage => _snapshot?.Settings.SwitchLocked == true ? "Connection switching is controlled by your WARP policy."
        : _snapshot?.ModeSwitchAllowed == false ? "Mode switching is controlled by your WARP policy." : "";
    public bool PolicyVisible => PolicyMessage.Length > 0;
    public string StartupAction => StartupEnabled ? "Disable startup" : "Enable startup";
    public string Version => File.Exists(CliPath) ? System.Diagnostics.FileVersionInfo.GetVersionInfo(CliPath).ProductVersion ?? "Unknown" : "Not installed";
    public string AppVersion => AppEnvironment.Version;
    public string DnsProtocol => _snapshot?.Settings.Mode switch
    {
        "warp+doh" or "doh" => "DNS over HTTPS",
        "warp+dot" or "dot" => "DNS over TLS",
        "warp" => "Standard DNS",
        "proxy" or "tunnel_only" => "Not used in this mode",
        _ => "Unavailable"
    };
    public string LiveDnsProtocol => !IsConnected ? "Off" : DnsProtocol;
    public string LiveTunnelProtocol => !IsConnected || _snapshot?.Settings.Mode is "doh" or "dot" ? "N/A" : ActiveTunnelProtocol;
    public string ConfiguredDnsSummary => $"Configured: {DnsProtocol}";
    public string ConfiguredTunnelSummary => $"Configured: {CurrentProtocol}";

    public MainPageViewModel()
    {
        _client = new WarpClient(new WarpCommandRunner(CliPath));
        CloseToTray = AppEnvironment.ReadSetting("CloseToTray") as bool? ?? true;
        DisconnectOnQuit = AppEnvironment.ReadSetting("DisconnectOnQuit") as bool? ?? false;
        ThemeIndex = AppEnvironment.ReadSetting("Theme") as int? ?? 0;
        PropertyChanged += OnStateChanged;
    }

    private void OnStateChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(IsBusy)) OnPropertyChanged(nameof(CanMaintainWarp));
        if (args.PropertyName is nameof(IsBusy) or nameof(ServiceAvailable) or nameof(IsTransitioning) or nameof(IsConnected) or nameof(HasRegistration) or nameof(IsOrganization)) UpdateAvailability();
        if (args.PropertyName == nameof(Status))
        {
            OnPropertyChanged(nameof(TrayTooltip));
            OnPropertyChanged(nameof(ConnectionTitle));
        }
        if (args.PropertyName == nameof(ConnectionFailure))
        {
            OnPropertyChanged(nameof(HasConnectionFailure));
            OnPropertyChanged(nameof(ConnectionTitle));
            OnPropertyChanged(nameof(ConnectionDescription));
            OnPropertyChanged(nameof(ConnectionAction));
        }
        if (args.PropertyName == nameof(StatusDescription)) OnPropertyChanged(nameof(ConnectionDescription));
    }

    private void UpdateAvailability()
    {
        NotifyFeatureAvailability();
        OnPropertyChanged(nameof(CanControl));
        OnPropertyChanged(nameof(CanPause));
        OnPropertyChanged(nameof(CanConfigure));
        OnPropertyChanged(nameof(CanChangeMode));
        OnPropertyChanged(nameof(CanApplyProxyPort));
        OnPropertyChanged(nameof(DnsProtocol));
        OnPropertyChanged(nameof(LiveDnsProtocol));
        OnPropertyChanged(nameof(LiveTunnelProtocol));
        OnPropertyChanged(nameof(ConfiguredDnsSummary));
        OnPropertyChanged(nameof(ConfiguredTunnelSummary));
        OnPropertyChanged(nameof(ConnectionAction));
        ToggleConnectionCommand.NotifyCanExecuteChanged();
        DisconnectConnectionCommand.NotifyCanExecuteChanged();
        SelectModeCommand.NotifyCanExecuteChanged();
    }

    private bool CanToggleConnection() => CanControl;

    [RelayCommand(CanExecute = nameof(CanToggleConnection))]
    private Task ToggleConnectionAsync() => RunAsync(async () =>
    {
        var reconnect = IsPaused || !IsConnected;
        CancelPause();
        await _client.SetConnectedAsync(reconnect, _lifetime.Token);
        ApplyStatus(await _client.ReadStatusAsync(_lifetime.Token));
    });

    [RelayCommand(CanExecute = nameof(CanToggleConnection))]
    private Task DisconnectConnectionAsync() => RunAsync(async () =>
    {
        CancelPause();
        await _client.SetConnectedAsync(false, _lifetime.Token);
        ApplyStatus(await _client.ReadStatusAsync(_lifetime.Token));
    });

    [RelayCommand] private Task RefreshAsync() => RunAsync(ReadAllAsync, indicateBusy: false);

    private async Task ReadAllAsync()
    {
        await ReadAccountAsync();
        var snapshot = await _client.ReadSnapshotAsync(_lifetime.Token, includeTrustedNetworks: HasRegistration && !IsOrganization);
        _snapshot = snapshot;
        ApplyStatus(snapshot.Status);
        CurrentMode = Modes.FirstOrDefault(x => x.Value == snapshot.Settings.Mode)?.Label ?? snapshot.Settings.Mode;
        CurrentProtocol = snapshot.Settings.Protocol.Equals("masque", StringComparison.OrdinalIgnoreCase) ? "MASQUE"
            : snapshot.Settings.Protocol.Equals("wireguard", StringComparison.OrdinalIgnoreCase) ? "WireGuard"
            : string.IsNullOrWhiteSpace(snapshot.Settings.Protocol) || snapshot.Settings.Protocol.StartsWith("auto", StringComparison.OrdinalIgnoreCase) ? "Automatic"
            : snapshot.Settings.Protocol;
        SelectedMode = Modes.FirstOrDefault(x => x.Value == snapshot.Settings.Mode);
        SelectedProtocol = snapshot.Settings.Protocol.Equals("wireguard", StringComparison.OrdinalIgnoreCase) ? "WireGuard"
            : snapshot.Settings.Protocol.Equals("masque", StringComparison.OrdinalIgnoreCase) ? "MASQUE" : "Automatic";
        DisableOnWifi = snapshot.Settings.DisableOnWifi;
        DisableOnEthernet = snapshot.Settings.DisableOnEthernet;
        var previousSsid = SelectedSsid;
        if (!TrustedSsids.SequenceEqual(snapshot.TrustedSsids))
        {
            TrustedSsids.Clear();
            foreach (var ssid in snapshot.TrustedSsids) TrustedSsids.Add(ssid);
        }
        SelectedSsid = previousSsid is not null && TrustedSsids.Contains(previousSsid) ? previousSsid : null;
        TrustedSummary = TrustedSsids.Count == 0
            ? "No Wi-Fi networks configured"
            : TrustedSsids.Count == 1 ? "1 Wi-Fi network configured" : $"{TrustedSsids.Count} Wi-Fi networks configured";
        var previousRoute = SelectedRoute;
        if (!Routes.SequenceEqual(snapshot.Settings.Routes))
        {
            Routes.Clear();
            foreach (var route in snapshot.Settings.Routes) Routes.Add(route);
        }
        SelectedRoute = previousRoute is not null && Routes.Contains(previousRoute) ? previousRoute : null;
        var routeScope = snapshot.Settings.SplitMode.Equals("include", StringComparison.OrdinalIgnoreCase)
            ? "Included routes - only these destinations use WARP" : "Excluded routes - these destinations bypass WARP";
        RouteSummary = $"{routeScope} ({Routes.Count})";
        var previousFallback = SelectedFallbackDomain;
        if (!FallbackDomains.SequenceEqual(snapshot.Settings.FallbackDomains))
        {
            FallbackDomains.Clear();
            foreach (var entry in snapshot.Settings.FallbackDomains) FallbackDomains.Add(entry);
        }
        SelectedFallbackDomain = previousFallback is not null && FallbackDomains.Contains(previousFallback) ? previousFallback : null;
        FallbackSummary = FallbackDomains.Count == 0
            ? "No fallback domains configured"
            : FallbackDomains.Count == 1 ? "1 domain configured" : $"{FallbackDomains.Count} domains configured";
        ApplyNetworkInfo(await _client.TryReadNetworkInfoAsync(_lifetime.Token));
        if (IsDiagnosticsActive && IsMainWindowVisible) await RefreshDiagnosticsDataAsync();
        else if (IsMainWindowVisible) await RefreshTunnelStatsAsync();
        await ReadRuntimeAsync();
        _lastSettingsRead = DateTime.UtcNow;
        OnPropertyChanged(nameof(PolicyMessage));
        OnPropertyChanged(nameof(PolicyVisible));
        UpdateAvailability();
    }

    private void ApplyNetworkInfo(WarpNetworkInfo? info)
    {
        if (info is null)
        {
            CurrentWifiSsid = "";
            NetworkInterfaceSummary = "Unavailable";
            NetworkIpAddress = "Unavailable";
            NetworkGateway = "Unavailable";
            NetworkDnsSummary = "Unavailable";
            CaptivePortalStatus = "Unavailable";
            HasCaptivePortal = false;
            return;
        }
        CurrentWifiSsid = info.Ssid;
        var label = string.IsNullOrWhiteSpace(info.InterfaceName) ? info.InterfaceKind : info.InterfaceName;
        if (!string.IsNullOrWhiteSpace(info.Ssid))
            label = $"{label} ({info.Ssid})";
        NetworkInterfaceSummary = !string.IsNullOrWhiteSpace(label) && !string.IsNullOrWhiteSpace(info.InterfaceKind)
            && !label.Equals(info.InterfaceKind, StringComparison.OrdinalIgnoreCase)
            ? $"{label} - {info.InterfaceKind}"
            : string.IsNullOrWhiteSpace(label) ? "Unavailable" : label;
        NetworkIpAddress = string.IsNullOrWhiteSpace(info.IpAddress) ? "Unavailable" : info.IpAddress;
        NetworkGateway = string.IsNullOrWhiteSpace(info.Gateway) ? "Unavailable" : info.Gateway;
        NetworkDnsSummary = info.DnsServers.Count == 0 ? "None"
            : info.DnsServers.Count == 1 ? info.DnsServers[0] : $"{info.DnsServers[0]} (+{info.DnsServers.Count - 1} more)";
        HasCaptivePortal = info.CaptivePortalDetected || Windows.Networking.Connectivity.NetworkInformation.GetInternetConnectionProfile()?.GetNetworkConnectivityLevel()
            == Windows.Networking.Connectivity.NetworkConnectivityLevel.ConstrainedInternetAccess;
        CaptivePortalStatus = HasCaptivePortal ? "Detected" : "None";
    }

    private void ApplyStatus(WarpStatus status)
    {
        if (status.IsConnected) CancelPause();
        IsConnected = status.IsConnected;
        IsTransitioning = status.IsTransitioning;
        ConnectionProgress = status.EstimatedProgress ?? double.NaN;
        ConnectionFailure = status.Failure;
        Status = status.State;
        StatusDescription = status.Description;
        StatusHeadline = status.Failure?.Title ?? (status.IsConnected || string.IsNullOrWhiteSpace(status.Reason)
            ? status.State
            : $"{status.State} - {FormatReason(status.Reason)}");
        var key = $"{status.State}|{status.Reason}";
        if (key != _statusKey)
        {
            _statusKey = key;
            StatusSinceText = $"Since {DateTime.Now:t}";
        }
        if (!status.IsConnected) ResetTunnelStats();
        ServiceAvailable = true;
        LastChecked = $"Checked {DateTime.Now:t}";
        ConnectionStatusChanged?.Invoke(status, _snapshot?.Settings.Mode);
    }

    private static string FormatReason(string reason) => reason switch
    {
        "SettingsChanged" => "settings changed",
        "Manual" => "manual",
        _ => reason
    };

    public async Task RefreshDiagnosticsDataAsync()
    {
        await RefreshTunnelStatsAsync();

        var sys = await _systemReader.SampleAsync();
        CpuPercent = sys.CpuPercent;
        CpuPercentText = $"{Math.Round(sys.CpuPercent):0}%";
        CpuTone = sys.CpuPercent >= 85 ? 3 : sys.CpuPercent >= 65 ? 2 : 1;
        MemoryPercent = sys.MemoryPercent;
        MemoryPercentText = $"{Math.Round(sys.MemoryPercent):0}%";
        MemoryTone = sys.MemoryPercent >= 85 ? 3 : sys.MemoryPercent >= 70 ? 2 : 1;
        SystemHardwareSummary = $"{sys.LogicalProcessors} CPUs - {sys.TotalMemoryGb} GB memory";
        DevicePathCpu = $"CPU {CpuPercentText}";
        DevicePathMemory = $"Memory {MemoryPercentText} of {sys.TotalMemoryGb} GB";
        BatterySummary = sys.BatterySummary;
        DiskSummary = sys.DiskSummary;

        TopCpuApps.Clear();
        foreach (var item in sys.TopCpuApps) TopCpuApps.Add(item);
        TopMemoryApps.Clear();
        foreach (var item in sys.TopMemoryApps) TopMemoryApps.Add(item);
        DiagnosticsSampled?.Invoke(this, EventArgs.Empty);
    }

    private static string FormatRate(double mbps) =>
        mbps < 0.01 ? "0 Mb/s" : mbps < 1 ? $"{mbps:0.00} Mb/s" : $"{mbps:0.0} Mb/s";

    public async Task PollAsync(bool isForeground = false)
    {
        if (!await _gate.WaitAsync(0)) return;
        try
        {
            if (_snapshot is null || DateTime.UtcNow - _lastSettingsRead > TimeSpan.FromSeconds(IsMainWindowVisible || isForeground ? 15 : 60)) await ReadAllAsync();
            else
            {
                ApplyStatus(await _client.ReadStatusAsync(_lifetime.Token));
                if (IsDiagnosticsActive && IsMainWindowVisible)
                {
                    ApplyNetworkInfo(await _client.TryReadNetworkInfoAsync(_lifetime.Token));
                    await RefreshDiagnosticsDataAsync();
                }
            }
            if (ErrorCode is "FailedToConnectToDaemon" or "Timeout" or "NotInstalled") { ErrorVisible = false; ErrorCode = ""; }
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception) { ShowError(exception, serviceRead: true); }
        finally { _gate.Release(); }
    }

    private async Task RunAsync(Func<Task> action, bool indicateBusy = true)
    {
        try { await _gate.WaitAsync(_lifetime.Token); }
        catch (OperationCanceledException) { return; }
        if (indicateBusy) IsBusy = true;
        ErrorVisible = false;
        Notice = "";
        try { await action(); }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception) { ShowError(exception, serviceRead: _snapshot is null); }
        finally { if (indicateBusy) IsBusy = false; _gate.Release(); }
    }

    private void ShowError(Exception exception, bool serviceRead)
    {
        ErrorCode = exception is WarpException warp ? warp.Code : exception.GetType().Name;
        ErrorMessage = exception.Message;
        ErrorVisible = true;
        HasServiceIssue = true;
        ServiceIssue = $"{ErrorCode}: {ErrorMessage}";
        var connectionError = serviceRead || ErrorCode is "FailedToConnectToDaemon" or "Timeout" or "NotInstalled";
        if (connectionError)
        {
            ServiceAvailable = false;
            IsConnected = false;
            IsTransitioning = false;
            ConnectionProgress = double.NaN;
            ConnectionFailure = null;
            Status = "Unavailable";
            StatusDescription = "The connection state could not be verified. Check the WARP service and refresh.";
            ResetTunnelStats();
        }
        OperationFailed?.Invoke(ErrorCode, connectionError);
    }

    [RelayCommand] private async Task ApplyModeAsync()
    {
        await RunAsync(async () =>
        {
            if (!ServiceAvailable || _snapshot?.ModeSwitchAllowed != true) throw new InvalidOperationException("WARP policy does not allow mode switching.");
            if (SelectedMode is null) throw new ArgumentException("Choose a connection mode.");
            await _client.SetModeAsync(SelectedMode.Value, _lifetime.Token);
            await ReadAllAsync();
            Notice = "Connection mode updated.";
        });
        SelectedMode = Modes.FirstOrDefault(x => x.Value == _snapshot?.Settings.Mode);
    }

    [RelayCommand(CanExecute = nameof(CanChangeMode))]
    private async Task SelectModeAsync(string mode)
    {
        SelectedMode = Modes.FirstOrDefault(item => item.Value == mode);
        await ApplyModeCommand.ExecuteAsync(null);
        OnPropertyChanged(nameof(SelectedMode));
    }

    [RelayCommand] private async Task ApplyProtocolAsync()
    {
        await RunAsync(async () =>
        {
            await _client.SetProtocolAsync(SelectedProtocol, _lifetime.Token);
            await ReadAllAsync();
            Notice = "Tunnel protocol updated.";
        });
        SelectedProtocol = Protocols.Contains(CurrentProtocol) ? CurrentProtocol : "Automatic";
    }

    [RelayCommand] private Task ApplyProxyPortAsync() => RunAsync(async () =>
    {
        await _client.SetProxyPortAsync(ProxyPort, _lifetime.Token);
        Notice = $"Proxy port set to {(int)ProxyPort}. It is used in Local SOCKS5 proxy mode.";
    });

    [RelayCommand] private Task AddSsidAsync() => RunAsync(async () =>
    {
        await _client.SetTrustedNetworkAsync(NewSsid, true, _lifetime.Token);
        NewSsid = "";
        await ReadAllAsync();
        Notice = "Trusted network added.";
    });

    [RelayCommand] private Task RemoveSsidAsync() => RunAsync(async () =>
    {
        if (SelectedSsid is null) throw new ArgumentException("Choose a trusted network to remove.");
        await _client.SetTrustedNetworkAsync(SelectedSsid, false, _lifetime.Token);
        await ReadAllAsync();
        Notice = "Trusted network removed.";
    });

    [RelayCommand] private async Task ApplyNetworkBypassAsync()
    {
        await RunAsync(async () =>
        {
            if (_snapshot is null) throw new InvalidOperationException("Refresh WARP settings first.");
            if (DisableOnWifi != _snapshot.Settings.DisableOnWifi) await _client.SetNetworkBypassAsync(true, DisableOnWifi, _lifetime.Token);
            if (DisableOnEthernet != _snapshot.Settings.DisableOnEthernet) await _client.SetNetworkBypassAsync(false, DisableOnEthernet, _lifetime.Token);
            await ReadAllAsync();
            Notice = "Network preferences updated.";
        });
        if (_snapshot is not null) { DisableOnWifi = _snapshot.Settings.DisableOnWifi; DisableOnEthernet = _snapshot.Settings.DisableOnEthernet; }
    }

    [RelayCommand] private Task AddRouteAsync() => RunAsync(async () =>
    {
        await _client.AddRouteAsync(RouteKind, NewRoute, _lifetime.Token);
        NewRoute = "";
        await ReadAllAsync();
        Notice = "Split tunnel destination added.";
    });

    [RelayCommand] private Task RemoveRouteAsync() => RunAsync(async () =>
    {
        if (SelectedRoute is null) throw new ArgumentException("Choose a route to remove.");
        await _client.RemoveRouteAsync(SelectedRoute, _lifetime.Token);
        await ReadAllAsync();
        Notice = "Split tunnel destination removed.";
    });

    [RelayCommand] private async Task EditRouteAsync(RouteEdit edit)
    {
        RouteEditSucceeded = false;
        await RunAsync(async () =>
        {
            await _client.EditRouteAsync(edit.Original, edit.Kind, edit.Value, _lifetime.Token);
            await ReadAllAsync();
            RouteEditSucceeded = true;
            Notice = "Split tunnel destination updated.";
        });
    }

    [RelayCommand] private Task ResetRoutesAsync() => RunAsync(async () =>
    {
        await _client.ResetRoutesAsync(_lifetime.Token);
        await ReadAllAsync();
        Notice = "Split tunnel destinations restored to defaults.";
    });

    [RelayCommand] private Task AddFallbackDomainAsync() => RunAsync(async () =>
    {
        await _client.AddFallbackDomainAsync(NewFallbackDomain, _lifetime.Token);
        NewFallbackDomain = "";
        await ReadAllAsync();
        Notice = "Fallback domain added.";
    });

    [RelayCommand] private Task RemoveFallbackDomainAsync() => RunAsync(async () =>
    {
        if (SelectedFallbackDomain is null) throw new ArgumentException("Choose a fallback domain to remove.");
        await _client.RemoveFallbackDomainAsync(SelectedFallbackDomain.Domain, _lifetime.Token);
        await ReadAllAsync();
        Notice = "Fallback domain removed.";
    });

    [RelayCommand] private Task ResetFallbackDomainsAsync() => RunAsync(async () =>
    {
        await _client.ResetFallbackDomainsAsync(_lifetime.Token);
        await ReadAllAsync();
        Notice = "Local domain fallback restored to defaults.";
    });

    [RelayCommand] private Task RotateKeysAsync() => RunAsync(async () =>
    {
        await _client.RotateKeysAsync(_lifetime.Token);
        await ReadAllAsync();
        Notice = "Encryption keys reset.";
    });

    public async Task ReadStartupAsync()
    {
        if (AppEnvironment.IsPortable)
        {
            StartupAvailable = false;
            StartupStatus = "Install the MSIX version to manage startup through Windows. You can also add a shortcut to this portable app to your Startup folder.";
            return;
        }
        try { _startupTask = await StartupTask.GetAsync("CloudflareOneFluentStartup"); UpdateStartupState(); }
        catch (Exception exception) { StartupAvailable = false; StartupStatus = $"Startup unavailable: {exception.Message}"; }
    }

    private void UpdateStartupState()
    {
        StartupEnabled = _startupTask?.State is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
        StartupAvailable = _startupTask?.State is StartupTaskState.Enabled or StartupTaskState.Disabled;
        StartupStatus = _startupTask?.State switch
        {
            StartupTaskState.Enabled => "Cloudfluent One starts in the notification area when you sign in to Windows.",
            StartupTaskState.Disabled => "Cloudfluent One starts only when you open it.",
            StartupTaskState.DisabledByUser => "Enable Cloudfluent One in Windows Settings → Apps → Startup.",
            _ => "Startup is controlled by Windows policy."
        };
        OnPropertyChanged(nameof(StartupAction));
    }

    [RelayCommand] private async Task ToggleStartupAsync()
    {
        if (_startupTask is null || !StartupAvailable) return;
        try
        {
            if (StartupEnabled) _startupTask.Disable(); else await _startupTask.RequestEnableAsync();
            UpdateStartupState();
        }
        catch (Exception exception) { ShowError(exception, serviceRead: false); }
    }

    partial void OnCloseToTrayChanged(bool value) => _preferences.Values["CloseToTray"] = value;
    partial void OnDisconnectOnQuitChanged(bool value) => _preferences.Values["DisconnectOnQuit"] = value;

    public async Task<bool> DisconnectForQuitAsync()
    {
        if (!DisconnectOnQuit) return true;
        var disconnected = false;
        await RunAsync(async () =>
        {
            CancelPause();
            var status = await _client.ReadStatusAsync(_lifetime.Token);
            if (status.State.Equals("Disconnected", StringComparison.OrdinalIgnoreCase)) { disconnected = true; return; }
            var snapshot = await _client.ReadSnapshotAsync(_lifetime.Token, includeTrustedNetworks: false);
            if (snapshot.Settings.SwitchLocked) throw new InvalidOperationException("Your organization policy does not allow disconnecting WARP. The app will stay open.");
            await _client.SetConnectedAsync(false, _lifetime.Token);
            status = await _client.ReadStatusAsync(_lifetime.Token);
            var deadline = DateTimeOffset.UtcNow.AddSeconds(10);
            while (!status.State.Equals("Disconnected", StringComparison.OrdinalIgnoreCase) && !status.IsFailure && DateTimeOffset.UtcNow < deadline)
            {
                await Task.Delay(250, _lifetime.Token);
                status = await _client.ReadStatusAsync(_lifetime.Token);
            }
            ApplyStatus(status);
            if (!status.State.Equals("Disconnected", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("WARP has not confirmed disconnection. The app will stay open. Wait, then quit again.");
            disconnected = true;
        });
        return disconnected;
    }
    partial void OnThemeIndexChanged(int value) => _preferences.Values["Theme"] = value;

    [RelayCommand] private void CopyDiagnostics()
    {
        var package = new DataPackage();
        package.SetText(BuildDiagnosticReport(false));
        Clipboard.SetContent(package);
        Notice = "Diagnostics copied. Account details and network identifiers are excluded.";
    }

    public void Dispose() { _lifetime.Cancel(); PropertyChanged -= OnStateChanged; }
}
