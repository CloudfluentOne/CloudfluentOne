namespace CloudflareOne_Fluent.Services;

internal static class TrayIconAppearance
{
    internal static string GetAssetName(string status, bool connected, bool transitioning, bool connectionFailure, bool lightTaskbar)
    {
        if (transitioning || status == "Checking") return "TrayIconConnecting.ico";
        if (connected) return connectionFailure ? "TrayIconAttention.ico" : "TrayIcon.ico";
        var state = connectionFailure || status == "Unavailable" ? "AttentionDisconnected" : "Disconnected";
        return $"TrayIcon{state}{(lightTaskbar ? "Light" : "Dark")}.ico";
    }
}
