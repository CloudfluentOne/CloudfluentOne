using System.Collections.ObjectModel;
using CloudflareOne_Fluent.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CloudflareOne_Fluent.ViewModels;

public partial class MainPageViewModel
{
    private DnsLogSession? _dnsLog;
    private readonly SemaphoreSlim _dnsGate = new(1, 1);
    [ObservableProperty] public partial bool DnsLogging { get; set; }
    [ObservableProperty] public partial string DnsLogStatus { get; set; } = "Logging is off. Start a session to see new DNS queries.";
    [ObservableProperty] public partial string DnsStats { get; set; } = "Select Refresh to read DNS statistics.";
    [ObservableProperty] public partial string DnsFallbackDetails { get; set; } = "Select Refresh to read default fallback resolvers.";
    public ObservableCollection<string> DnsQueries { get; } = [];

    public async Task RefreshDnsStatsAsync()
    {
        await RunAsync(async () =>
        {
            try { DnsStats = FormatFeature(await _client.ReadFeatureAsync("dns-stats", _lifetime.Token)); }
            catch (CloudflareOne.Core.WarpException error) { DnsStats = error.Message; throw; }
            DnsFallbackDetails = FormatFeature(await _client.ReadFeatureAsync("dns-fallbacks", _lifetime.Token));
        });
    }

    public async Task StartDnsLoggingAsync()
    {
        await _dnsGate.WaitAsync();
        try
        {
            if (DnsLogging) return;
            _dnsLog ??= new DnsLogSession(_client, CliPath);
            await _dnsLog.StartAsync(_lifetime.Token);
            DnsQueries.Clear();
            DnsLogging = true;
            DnsLogStatus = "Showing new queries - this session stops after 10 minutes, when you leave this page, or when the app is hidden.";
        }
        catch (Exception error)
        {
            DnsLogging = _dnsLog?.IsActive == true;
            ShowError(error, serviceRead: false);
            DnsLogStatus = DnsLogging
                ? "DNS logging is still enabled. Select Stop to retry disabling it. " + error.Message
                : "Could not start DNS logging. " + error.Message;
        }
        finally { _dnsGate.Release(); }
    }

    public async Task StopDnsLoggingAsync()
    {
        await _dnsGate.WaitAsync();
        try
        {
            if (_dnsLog is null || !DnsLogging) return;
            await _dnsLog.StopAsync();
            DnsLogging = false;
            DnsLogStatus = "Logging stopped. Cloudflare may retain its local DNS log file. Clear removes only the rows shown here.";
        }
        catch (Exception error) { ShowError(error, serviceRead: false); DnsLogStatus = "Could not disable DNS logging. Try Stop again. " + error.Message; }
        finally { _dnsGate.Release(); }
    }

    public async Task SampleDnsLogAsync()
    {
        if (!DnsLogging || _dnsLog is null || !await _dnsGate.WaitAsync(0)) return;
        var expired = false;
        try
        {
            expired = DateTimeOffset.UtcNow >= _dnsLog.Deadline;
            if (!expired)
                foreach (var line in await _dnsLog.ReadAsync())
                {
                    DnsQueries.Add(line);
                    if (DnsQueries.Count > 200) DnsQueries.RemoveAt(0);
                }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CloudflareOne.Core.WarpException or System.Text.Json.JsonException)
        {
            DnsLogStatus = "Could not read Cloudflare's DNS stream. " + error.Message;
            expired = true;
        }
        finally { _dnsGate.Release(); }
        if (expired) await StopDnsLoggingAsync();
    }
}
