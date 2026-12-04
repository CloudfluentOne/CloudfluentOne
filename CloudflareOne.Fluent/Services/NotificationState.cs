using CloudflareOne.Core;

namespace CloudflareOne_Fluent.Services;

internal sealed record NotificationMessage(string Title, string Body, string Tag);

internal sealed class NotificationState
{
    private bool? _connected;
    private string? _lastError;
    private bool _connectionError;
    private bool _trayHintShown;

    internal NotificationMessage? Observe(WarpStatus status, string? mode)
    {
        if (status.IsTransitioning) return null;
        if (status.Failure is { } failure)
            return Error(failure.Code, failure.Title, failure.Summary, connectionError: true);
        if (!status.IsConnected && !status.State.Equals("Disconnected", StringComparison.OrdinalIgnoreCase)) return null;

        var changed = _connected.HasValue && _connected != status.IsConnected;
        var recovered = _connectionError && status.IsConnected;
        _connected = status.IsConnected;
        _lastError = null;
        _connectionError = false;
        if (!changed && !recovered) return null;

        if (!status.IsConnected)
            return new("Disconnected", "Your Cloudflare connection is disconnected. Open Cloudfluent One to reconnect or view its status.", "connection");

        var body = mode switch
        {
            "doh" or "dot" => "DNS protection is active. Your Internet traffic is not routed through WARP.",
            "proxy" => "The local WARP proxy is ready. Apps configured to use this proxy can now connect through WARP.",
            "warp+doh" or "warp+dot" => "Your traffic and DNS requests are now routed through WARP.",
            "warp" or "tunnel_only" => "Your traffic is now routed through WARP.",
            _ => "Your Cloudflare connection is active. Open Cloudfluent One to view its status."
        };
        return new("Connected", body, "connection");
    }

    internal NotificationMessage? ReportError(string code, bool connectionError)
    {
        var (title, body) = code switch
        {
            "NotInstalled" => ("WARP is not installed", "Install Cloudflare WARP from Settings to use your Cloudflare connection."),
            "FailedToConnectToDaemon" => ("WARP service unavailable", "Cloudfluent One could not reach the WARP service. Open the app to review the error."),
            "Timeout" => ("WARP did not respond", "The request timed out. Open Cloudfluent One to check the connection and try again."),
            _ => ("An action could not be completed", "Open Cloudfluent One to review the error and try again.")
        };
        return Error($"operation:{code}", title, body, connectionError);
    }

    private NotificationMessage? Error(string key, string title, string body, bool connectionError)
    {
        _connectionError |= connectionError;
        if (_lastError == key) return null;
        _lastError = key;
        return new(title, body, connectionError ? "connection" : "error");
    }

    internal NotificationMessage? MinimizedToTray()
    {
        if (_trayHintShown) return null;
        _trayHintShown = true;
        return new("Cloudfluent One is minimized to tray",
            "Cloudfluent One is now running in the background. Click this notification or the tray icon to restore the window.", "tray");
    }
}
