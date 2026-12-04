using CloudflareOne_Fluent.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CloudflareOne_Fluent.ViewModels;

public partial class MainPageViewModel
{
    [ObservableProperty] public partial string DataCenter { get; set; } = "N/A";
    [ObservableProperty] public partial string TunnelIPv4 { get; set; } = "N/A";
    [ObservableProperty] public partial string TunnelIPv6 { get; set; } = "N/A";
    [ObservableProperty] public partial string DiagnosticConnectionDetails { get; set; } = "";
    [ObservableProperty] public partial string ConnectionQuality { get; set; } = "";
    [ObservableProperty] public partial int LatencyTone { get; set; }
    [ObservableProperty] public partial int LossTone { get; set; }
    [ObservableProperty] public partial string CloudflarePathTitle { get; set; } = "Cloudflare data center";
    [ObservableProperty] public partial string CloudflarePathDetails { get; set; } = "Not connected";
    public double? TunnelLatencyMs { get; private set; }
    public double? TunnelLossPercent { get; private set; }
    public double? TunnelInMbps { get; private set; }
    public double? TunnelOutMbps { get; private set; }

    private async Task RefreshTunnelStatsAsync()
    {
        if (!IsConnected || _snapshot?.Settings.Mode is "doh" or "dot")
        {
            ResetTunnelStats();
            DiagnosticConnectionDetails = IsConnected ? "DNS-only mode - no WARP tunnel" : "";
            return;
        }

        var stats = await _client.TryReadTunnelStatsAsync(_lifetime.Token);
        ActiveTunnelProtocol = string.IsNullOrWhiteSpace(stats?.Protocol) ? "Not reported" : stats.Protocol;
        DataCenter = string.IsNullOrWhiteSpace(stats?.Colo) ? "Not reported" : stats.Colo;
        (TunnelIPv4, TunnelIPv6) = await Task.Run(SystemDiagnosticsReader.ReadTunnelAddresses);
        OnPropertyChanged(nameof(LiveTunnelProtocol));
        TunnelLatencyMs = stats?.LatencyMs;
        TunnelLossPercent = stats?.LossPercent;
        TunnelLatency = TunnelLatencyMs is { } ms ? $"{ms:0.#} ms" : "—";
        TunnelLoss = TunnelLossPercent is { } loss ? $"{loss:0.##}%" : "—";
        var health = TunnelHealth.From(TunnelLatencyMs, TunnelLossPercent);
        LatencyTone = health.LatencyTone;
        LossTone = health.LossTone;
        TunnelMetricTone = health.Tone;
        ConnectionQuality = health.Description;
        DiagnosticConnectionDetails = ActiveTunnelProtocol + (stats?.Colo.Length > 0 ? $" via {stats.Colo} data center" : "");
        CloudflarePathTitle = stats?.Colo.Length > 0 ? $"{stats.Colo} data center" : "Cloudflare data center";
        CloudflarePathStatus = TunnelLatency;
        CloudflarePathDetails = TunnelLossPercent is null ? "Tunnel loss not reported" : $"Tunnel round trip - {TunnelLoss} loss";

        var now = DateTime.UtcNow;
        TunnelInMbps = null;
        TunnelOutMbps = null;
        if (stats?.ReceivedBytes is { } rx && stats.SentBytes is { } tx && _prevRxBytes is { } previousRx && _prevTxBytes is { } previousTx
            && rx >= previousRx && tx >= previousTx && now - _prevStatsAt <= TimeSpan.FromSeconds(20))
        {
            var seconds = Math.Max(0.25, (now - _prevStatsAt).TotalSeconds);
            TunnelInMbps = (rx - previousRx) * 8.0 / (seconds * 1_000_000.0);
            TunnelOutMbps = (tx - previousTx) * 8.0 / (seconds * 1_000_000.0);
        }
        TunnelTrafficIn = TunnelInMbps is { } incoming ? FormatRate(incoming) : stats?.ReceivedBytes is null ? "—" : "Sampling…";
        TunnelTrafficOut = TunnelOutMbps is { } outgoing ? FormatRate(outgoing) : stats?.SentBytes is null ? "—" : "Sampling…";
        _prevRxBytes = stats?.ReceivedBytes;
        _prevTxBytes = stats?.SentBytes;
        _prevStatsAt = now;
    }

    private void ResetTunnelStats()
    {
        ActiveTunnelProtocol = "N/A";
        DataCenter = "N/A";
        TunnelIPv4 = "N/A";
        TunnelIPv6 = "N/A";
        DiagnosticConnectionDetails = "";
        ConnectionQuality = "";
        CloudflarePathTitle = "Cloudflare data center";
        CloudflarePathStatus = "Not connected";
        CloudflarePathDetails = "Tunnel readings are available while connected";
        TunnelLatency = "—";
        TunnelLoss = "—";
        TunnelTrafficIn = "—";
        TunnelTrafficOut = "—";
        TunnelLatencyMs = TunnelLossPercent = TunnelInMbps = TunnelOutMbps = null;
        TunnelMetricTone = LatencyTone = LossTone = 0;
        _prevRxBytes = _prevTxBytes = null;
    }
}
