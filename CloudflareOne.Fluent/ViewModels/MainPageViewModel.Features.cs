using System.Collections.ObjectModel;
using System.Text;
using System.Text.Json;
using CloudflareOne.Core;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CloudflareOne_Fluent.ViewModels;

public partial class MainPageViewModel
{
    public IReadOnlyList<DependencyInfo> Dependencies { get; } = DependencyInfo.ReadInstalled();
    private DateTime _lastSettingsRead;
    private WarpProfile? _profile;
    [ObservableProperty] public partial bool IsOrganization { get; set; }
    [ObservableProperty] public partial bool HasRegistration { get; set; }
    [ObservableProperty] public partial bool EnrollmentPending { get; set; }
    [ObservableProperty] public partial string AccountType { get; set; } = "Not checked";
    [ObservableProperty] public partial string RegistrationId { get; set; } = "Not available";
    [ObservableProperty] public partial string DeviceId { get; set; } = "Not available";
    [ObservableProperty] public partial string ProfileStatus { get; set; } = "Reading registration…";
    [ObservableProperty] public partial string OrganizationName { get; set; } = "Personal account";
    [ObservableProperty] public partial string RuntimeDetails { get; set; } = "Not checked";
    [ObservableProperty] public partial string ActiveTunnelProtocol { get; set; } = "Not reported";
    [ObservableProperty] public partial string HealthDetails { get; set; } = "No service errors recorded.";
    [ObservableProperty] public partial string FeatureResults { get; set; } = "Select an information row to read from WARP.";
    [ObservableProperty] public partial string FamiliesStatus { get; set; } = "Current value is not reported by this CLI";
    [ObservableProperty] public partial bool HasServiceIssue { get; set; }
    [ObservableProperty] public partial string ServiceIssue { get; set; } = "No unresolved errors recorded.";
    public ObservableCollection<AccountDevice> AccountDevices { get; } = [];
    public ObservableCollection<VirtualNetwork> VirtualNetworks { get; } = [];
    public string MaskedLicense => string.IsNullOrEmpty(_profile?.License) ? "Not available" : $"••••-••••-••••-{_profile.License[^Math.Min(4, _profile.License.Length)..]}";
    public bool HasLicense => !string.IsNullOrEmpty(_profile?.License);
    internal string CurrentLicense => _profile?.License ?? "";

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void CopyLicense()
    {
        if (!HasLicense) return;
        var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
        package.SetText(_profile!.License);
        Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
        Notice = "License key copied.";
    }
    public bool CanUseService => ServiceAvailable && !IsBusy;
    public bool CanUsePersonalFeatures => CanUseService && HasRegistration && !IsOrganization;
    public bool CanUseOrganizationFeatures => CanUseService && HasRegistration && IsOrganization;
    public bool ProfileNeedsSetup => !HasRegistration && ServiceAvailable;
    public bool IsPersonalProfile => HasRegistration && !IsOrganization;
    public bool ShowTeamLogin => !IsOrganization && !EnrollmentPending;

    private async Task ReadAccountAsync()
    {
        try
        {
            _profile = WarpProfile.Parse(await _client.ReadFeatureAsync("registration", _lifetime.Token));
            HasRegistration = true;
            IsOrganization = _profile.IsOrganization;
            if (IsOrganization) EnrollmentPending = false;
            AccountType = _profile.AccountType == "free" ? "WARP" : _profile.AccountType;
            RegistrationId = _profile.RegistrationId;
            DeviceId = _profile.DeviceId;
            ProfileStatus = _profile.Managed ? "Registration managed by your organization" : "Registered with Cloudflare";
            if (IsOrganization)
            {
                var org = await _client.ReadFeatureAsync("organization", _lifetime.Token);
                OrganizationName = WarpStatus.Text(org, "organization", "Organization");
            }
            else OrganizationName = "Personal account";
        }
        catch (WarpException error)
        {
            _profile = null;
            HasRegistration = false;
            IsOrganization = false;
            AccountType = "Unavailable";
            RegistrationId = DeviceId = "Not available";
            ProfileStatus = $"{error.Code}: {error.Message}";
        }
        OnPropertyChanged(nameof(MaskedLicense));
        OnPropertyChanged(nameof(HasLicense));
        NotifyFeatureAvailability();
    }

    private void NotifyFeatureAvailability()
    {
        OnPropertyChanged(nameof(CanUseService));
        OnPropertyChanged(nameof(CanUsePersonalFeatures));
        OnPropertyChanged(nameof(CanUseOrganizationFeatures));
        OnPropertyChanged(nameof(ProfileNeedsSetup));
        OnPropertyChanged(nameof(IsPersonalProfile));
        OnPropertyChanged(nameof(ShowTeamLogin));
    }

    public async Task<bool> PerformFeatureAsync(Func<CancellationToken, Task> action, string success, bool refresh = true, bool sensitive = false)
    {
        var completed = false;
        await RunAsync(async () =>
        {
            try { await action(_lifetime.Token); }
            catch (WarpException error) when (sensitive) { throw new WarpException(error.Code, $"Cloudflare rejected the request ({error.Code}). The entered credential has not been saved by Cloudfluent One."); }
            completed = true;
            if (refresh) await ReadAllAsync();
            Notice = success;
        });
        return completed && !ErrorVisible;
    }

    public Task<bool> SetFamiliesAsync(string mode) => PerformFeatureAsync(async token =>
    {
        await _client.SetFamiliesAsync(mode, token);
        FamiliesStatus = $"Last applied in Cloudfluent One: {mode switch { "off" => "Off", "malware" => "Block malware", _ => "Block malware and adult content" }}";
    }, "Families setting applied. The service's current value is not exposed by this CLI.");

    public Task<bool> ChangeLicenseAsync(string license) => PerformFeatureAsync(t => _client.SetLicenseAsync(license, t), "License updated.", sensitive: true);
    public Task<bool> RegisterAsync(string? team, bool accepted) => PerformFeatureAsync(async t =>
    {
        await _client.RegisterAsync(team, accepted, t);
        EnrollmentPending = team is not null;
        NotifyFeatureAvailability();
    },
        team is null ? "Registration created. Connect when you are ready." : "Complete enrollment in your browser, then refresh Profile. A command success does not prove enrollment completed.", sensitive: true);
    public Task<bool> CompleteRegistrationAsync(string callback) => PerformFeatureAsync(t => _client.CompleteRegistrationAsync(callback, t), "Registration callback submitted. Check the registration details.", sensitive: true);
    public Task<bool> DeleteRegistrationAsync() => PerformFeatureAsync(t => _client.DeleteRegistrationAsync(t), "Registration removed. Set up a new registration before connecting.");
    public Task<bool> ReauthenticateAsync() => PerformFeatureAsync(t => _client.ReauthenticateAsync(t), "Reauthentication requested. Complete any browser prompt.");
    public Task<bool> UnlockAsync(string code) => PerformFeatureAsync(t => _client.UnlockAsync(code, t), "Administrator override applied.", sensitive: true);
    public Task<bool> SetLocalAccessAsync(bool enabled) => PerformFeatureAsync(t => _client.SetLocalAccessAsync(enabled, t), enabled ? "Local network access requested." : "Local network override ended.");
    public Task<bool> SetVirtualNetworkAsync(string id) => PerformFeatureAsync(t => _client.SetVirtualNetworkAsync(id, t), "Virtual network selected.");
    public Task<bool> SetAccelerationAsync(string mode) => PerformFeatureAsync(t => _client.SetAccelerationAsync(mode, t), "Endpoint selection updated.");
    public Task<bool> AuthorizeUninstallAsync(string code) => PerformFeatureAsync(t => _client.AuthorizeUninstallAsync(code, t), "Protected operation authorized by Cloudflare.", sensitive: true);
    public Task<bool> SetEndpointAsync(string kind, string value) => PerformFeatureAsync(t => _client.SetEndpointAsync(kind, value, t), "Endpoint preference updated.");
    public Task<bool> EditFallbackAsync(string original, string replacement) => PerformFeatureAsync(t => _client.EditFallbackAsync(original, replacement, t), "Fallback domain updated.");
    public Task<bool> EditSsidAsync(string original, string replacement) => PerformFeatureAsync(t => _client.EditTrustedNetworkAsync(original, replacement, t), "Trusted network updated.");

    public async Task ReadAccountDevicesAsync(bool announce = true)
    {
        await PerformFeatureAsync(async token =>
        {
            var json = await _client.ReadFeatureAsync("devices", token);
            var entries = json.ValueKind == JsonValueKind.Array ? json.EnumerateArray().ToArray() : [json];
            AccountDevices.Clear();
            foreach (var entry in entries)
            {
                var id = WarpStatus.Text(entry, "device_id");
                var name = WarpStatus.Text(entry, "name");
                var os = WarpStatus.Text(entry, "os");
                AccountDevices.Add(new(id, string.IsNullOrWhiteSpace(name) ? id == DeviceId ? "This device" : os : name, os,
                    entry.TryGetProperty("active", out var active) && active.ValueKind == JsonValueKind.True));
            }
        }, announce ? "Linked devices refreshed." : "", refresh: false);
    }

    public async Task ReadFeatureAsync(string feature)
    {
        await PerformFeatureAsync(async token =>
        {
            var json = await _client.ReadFeatureAsync(feature, token);
            FeatureResults = FormatFeature(json);
            if (feature == "vnets")
            {
                VirtualNetworks.Clear();
                var active = WarpStatus.Text(json, "active_vnet_id");
                if (json.TryGetProperty("virtual_networks", out var networks) && networks.ValueKind == JsonValueKind.Array)
                    foreach (var entry in networks.EnumerateArray())
                        VirtualNetworks.Add(new(WarpStatus.Text(entry, "id"), WarpStatus.Text(entry, "name"), WarpStatus.Text(entry, "id") == active));
            }
        }, "Information refreshed.", refresh: false);
    }

    private static string FormatFeature(JsonElement json)
    {
        var lines = new List<string>();
        void Visit(JsonElement value, string label, int depth)
        {
            if (lines.Count >= 200 || depth > 6) return;
            if (label.Contains("license", StringComparison.OrdinalIgnoreCase) || label.Contains("token", StringComparison.OrdinalIgnoreCase)
                || label.Contains("secret", StringComparison.OrdinalIgnoreCase)) return;
            if (value.ValueKind == JsonValueKind.Object)
                foreach (var property in value.EnumerateObject()) Visit(property.Value, label.Length == 0 ? property.Name : $"{label} / {property.Name}", depth + 1);
            else if (value.ValueKind == JsonValueKind.Array)
            {
                var i = 0; foreach (var item in value.EnumerateArray()) Visit(item, $"{label} [{++i}]", depth + 1);
                if (i == 0) lines.Add($"{label.Replace('_', ' ')}: None");
            }
            else lines.Add($"{label.Replace('_', ' ')}: {(value.ValueKind == JsonValueKind.Null ? "Not reported" : value.ToString())}");
        }
        Visit(json, "", 0);
        if (lines.Count >= 200) lines.Add("Additional details were omitted from this view. Use the CLI to read the complete response.");
        return string.Join(Environment.NewLine, lines);
    }

    public async Task<Uri?> ReadSupportUriAsync()
    {
        Uri? result = null;
        await PerformFeatureAsync(async token =>
        {
            var json = await _client.ReadFeatureAsync("support", token);
            var text = json.ValueKind == JsonValueKind.String ? json.GetString() : WarpStatus.Text(json, "url");
            if (!Uri.TryCreate(text, UriKind.Absolute, out result) || result.Scheme is not ("https" or "mailto"))
                throw new InvalidOperationException("Your organization has not provided a supported help destination.");
        }, "Opening organization support.", refresh: false);
        return result;
    }

    private async Task ReadRuntimeAsync()
    {
        try
        {
            var json = await _client.ReadFeatureAsync("acceleration", _lifetime.Token);
            var tunnel = WarpStatus.Text(json, "selected_warp_endpoints", "Not reported");
            var api = WarpStatus.Text(json, "selected_api_endpoints", "Not reported");
            RuntimeDetails = $"Tunnel endpoints: {tunnel}\nAPI endpoints: {api}";
            if (json.TryGetProperty("warp_stats", out var stats) && stats.ValueKind == JsonValueKind.Object)
                RuntimeDetails += $"\n{FormatFeature(stats)}";
        }
        catch (WarpException error) { RuntimeDetails = $"Runtime endpoint details unavailable ({error.Code})."; }
    }

    public string BuildDiagnosticReport(bool includeNetworkDetails)
    {
        var report = new StringBuilder();
        report.AppendLine($"Cloudfluent One {AppVersion} - {DateTimeOffset.Now:f}");
        report.AppendLine($"WARP: {Version}\nStatus: {Status}\nMode: {CurrentMode}\nConfigured tunnel: {CurrentProtocol}\nActive tunnel: {ActiveTunnelProtocol}");
        report.AppendLine($"Latency: {TunnelLatency}\nTunnel loss: {TunnelLoss}\nTraffic in: {TunnelTrafficIn}\nTraffic out: {TunnelTrafficOut}");
        report.AppendLine($"CPU: {CpuPercentText}\nMemory: {MemoryPercentText}\nBattery: {BatterySummary}\nDisk: {DiskSummary}\nCaptive portal: {CaptivePortalStatus}");
        report.AppendLine($"Error code: {ErrorCode}\n{LastChecked}");
        if (includeNetworkDetails)
            report.AppendLine($"Network: {NetworkInterfaceSummary}\nIP: {NetworkIpAddress}\nGateway: {NetworkGateway}\nDNS: {NetworkDnsSummary}\nData center: {DataCenter}\nTunnel IPv4: {TunnelIPv4}\nTunnel IPv6: {TunnelIPv6}\n{RuntimeDetails}");
        report.AppendLine(includeNetworkDetails ? "Network identifiers included by request. License keys and authentication tokens excluded." : "Account details, process names, IP addresses, routes, and network names excluded.");
        return report.ToString();
    }
}
