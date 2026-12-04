using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;

namespace CloudflareOne.Core;

public sealed class WarpException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public record CommandResult(int ExitCode, string Output, string Error);

public interface IWarpCommandRunner
{
    Task<CommandResult> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken);
}

public sealed class WarpCommandRunner(string executable, TimeSpan? timeout = null) : IWarpCommandRunner
{
    public async Task<CommandResult> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        if (!File.Exists(executable))
            throw new WarpException("NotInstalled", "Install Cloudflare WARP to use this app. Its background service provides the connection.");

        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            }
        };
        process.StartInfo.ArgumentList.Add("--json");
        process.StartInfo.ArgumentList.Add("--no-ansi");
        process.StartInfo.ArgumentList.Add("--no-paginate");
        foreach (var argument in arguments)
            process.StartInfo.ArgumentList.Add(argument);

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout ?? TimeSpan.FromSeconds(12));
        try
        {
            process.Start();
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            try
            {
                await process.WaitForExitAsync(deadline.Token);
            }
            catch (OperationCanceledException)
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(CancellationToken.None);
                throw;
            }
            return new CommandResult(process.ExitCode, await output, await error);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new WarpException("Timeout", "WARP did not respond within 12 seconds. Check that its background service is running, then refresh.");
        }
    }
}

public record WarpStatus(string State, string Reason, string FailureCode = "")
{
    private (int Step, string Description) ConnectionStage => Reason switch
    {
        "InitializingSettings" => (1, "Verifying connection settings"),
        "CheckingNetwork" => (2, "Validating network"),
        "PerformingHappyEyeballs" => (3, "Initializing IP connection"),
        "EstablishingConnection" => (4, "Establishing a connection"),
        "InitializingTunnelInterface" => (5, "Initializing tunnel interface"),
        "StartingPacketTunnel" => (6, "Starting the tunnel"),
        "ConnectingPacketTunnel" => (7, "Connecting to Cloudflare"),
        "ConfiguringInitialFirewall" => (8, "Configuring the firewall"),
        "SettingRoutes" => (9, "Setting up network routes"),
        "ConfiguringFirewallRules" => (10, "Configuring firewall rules"),
        "CheckingForRouteToDnsEndpoint" => (11, "Checking connectivity to DNS"),
        "ConfiguringLocalSockets" => (12, "Setting up local DNS communication"),
        "ConfiguringLocalDnsProxy" => (13, "Configuring local DNS proxy"),
        "ApplyingDnsSettings" => (14, "Applying DNS settings"),
        "ConfiguringForwardProxy" => (15, "Configuring the SOCKS proxy"),
        "PerformingConnectivityChecks" => (16, "Performing connectivity checks"),
        "ValidatingDnsConfiguration" => (17, "Validating DNS configuration"),
        "ValidatingProxyConfiguration" => (18, "Validating SOCKS proxy configuration"),
        "EnsuringMtlsIdentity" => (19, "Verifying device identity"),
        _ => (0, "WARP is establishing a connection.")
    };
    // Stage-based estimate: modes can skip steps, and only Connected represents completion.
    public int? EstimatedProgress => IsConnected ? 100
        : State.Equals("Connecting", StringComparison.OrdinalIgnoreCase) ? ConnectionStage.Step * 100 / 20 : null;
    public bool IsConnected => State.Equals("Connected", StringComparison.OrdinalIgnoreCase);
    public bool IsTransitioning => State.Equals("Connecting", StringComparison.OrdinalIgnoreCase)
        || State.Equals("Disconnecting", StringComparison.OrdinalIgnoreCase);
    public bool IsFailure => State.Equals("Unable", StringComparison.OrdinalIgnoreCase)
        || State.Equals("Error", StringComparison.OrdinalIgnoreCase)
        || State.Equals("Failed", StringComparison.OrdinalIgnoreCase)
        || (!IsConnected && !IsTransitioning && (Reason == "ConnectivityCheckFailed" || FailureCode.Length > 0));
    public WarpConnectionFailure? Failure => IsFailure ? WarpConnectionFailure.Create(Reason, FailureCode) : null;
    public string Description => Failure?.Description ?? (State.ToLowerInvariant() switch
    {
        "connected" => "Your selected WARP mode is active.",
        "connecting" => ConnectionStage.Description,
        "disconnecting" => "WARP is disconnecting.",
        "disconnected" when Reason.Equals("Manual", StringComparison.OrdinalIgnoreCase) => "Connect when you are ready.",
        "disconnected" when Reason.Equals("SettingsChanged", StringComparison.OrdinalIgnoreCase) => "Connection settings changed. Connect when you are ready.",
        "disconnected" => "WARP is disconnected.",
        _ => "Refresh to check the WARP service."
    });

    public static WarpStatus Parse(JsonElement json)
    {
        var reason = json.TryGetProperty("reason", out var value) && value.ValueKind == JsonValueKind.Object
            ? value.EnumerateObject().Select(property => property.Name).FirstOrDefault() ?? ""
            : Text(json, "reason");
        var status = new WarpStatus(Text(json, "status", "Unknown"), reason);
        var code = status.IsFailure || reason.StartsWith("CF_", StringComparison.Ordinal)
            ? WarpConnectionFailure.ReadCode(value) : "";
        return status with { FailureCode = code };
    }

    public static string Text(JsonElement json, string key, string fallback = "") =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(key, out var value)
            ? value.ValueKind == JsonValueKind.String ? value.GetString() ?? fallback : value.ToString()
            : fallback;
}

public record RouteEntry(string Kind, string Value, string Description);

public record FallbackDomainEntry(string Domain, string Description);

public record WarpNetworkInfo(string InterfaceName, string InterfaceKind, string Ssid, string IpAddress,
    string Gateway, IReadOnlyList<string> DnsServers, bool CaptivePortalDetected)
{
    public static WarpNetworkInfo Parse(JsonElement json)
    {
        var dns = new List<string>();
        if (json.TryGetProperty("dns_servers", out var servers) && servers.ValueKind == JsonValueKind.Array)
        {
            foreach (var server in servers.EnumerateArray())
            {
                var value = server.ValueKind == JsonValueKind.String ? server.GetString() : WarpStatus.Text(server, "address");
                if (!string.IsNullOrWhiteSpace(value)) dns.Add(value);
            }
        }
        var iface = json.TryGetProperty("v4_iface", out var v4) && v4.ValueKind == JsonValueKind.Object ? v4 : default;
        return new WarpNetworkInfo(
            WarpStatus.Text(iface, "name"),
            WarpStatus.Text(iface, "kind"),
            WarpStatus.Text(iface, "ssid"),
            WarpStatus.Text(iface, "address"),
            WarpStatus.Text(iface, "gateway"),
            dns,
            json.TryGetProperty("captive_portal_detected", out var portal) && portal.ValueKind == JsonValueKind.True);
    }
}

public record WarpTunnelStats(double? LatencyMs, double? LossPercent, long? ReceivedBytes, long? SentBytes, string Colo)
{
    public string Protocol { get; init; } = "";

    public static WarpTunnelStats Parse(JsonElement json)
    {
        var loss = Number(json, "loss_percent", "packet_loss", "loss");
        if (loss is null && Number(json, "estimated_loss") is { } fraction && fraction <= 1) loss = fraction * 100;
        var colo = WarpStatus.Text(json, "colo");
        if (colo.Length == 0 && json.TryGetProperty("edge", out var edge) && edge.ValueKind == JsonValueKind.Object)
            colo = WarpStatus.Text(edge, "colo");
        return new(
            Number(json, "latency_ms", "latency", "estimated_latency_ms"),
            loss is <= 100 ? loss : null,
            Integer(json, "bytes_received", "received_bytes", "rx_bytes", "bytes_in"),
            Integer(json, "bytes_sent", "sent_bytes", "tx_bytes", "bytes_out"),
            colo) { Protocol = WarpStatus.Text(json, "protocol") };
    }

    private static double? Number(JsonElement json, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (json.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && double.IsFinite(d) && d >= 0)
                return d;
        }
        return null;
    }

    private static long? Integer(JsonElement json, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (json.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var l) && l >= 0)
                return l;
        }
        return null;
    }
}

public record WarpSettings(string Mode, string Protocol, bool SwitchLocked, bool DisableOnWifi,
    bool DisableOnEthernet, string SplitMode, IReadOnlyList<RouteEntry> Routes,
    IReadOnlyList<FallbackDomainEntry> FallbackDomains)
{
    public static WarpSettings Parse(JsonElement root)
    {
        if (!root.TryGetProperty("settings", out var settings))
            throw new WarpException("InvalidResponse", "WARP returned settings in an unrecognized format.");
        var routes = new List<RouteEntry>();
        AddRoutes(settings, "split_tunnel_hosts", "Domain", routes);
        AddRoutes(settings, "split_tunnel_ips", "IP range", routes);
        var fallbackDomains = new List<FallbackDomainEntry>();
        AddFallbackDomains(settings, "fallback_domains", fallbackDomains);
        return new WarpSettings(WarpStatus.Text(settings, "operation_mode"),
            WarpStatus.Text(settings, "warp_tunnel_protocol"), Flag(settings, "switch_locked"),
            Flag(settings, "disable_for_wifi"), Flag(settings, "disable_for_ethernet"),
            WarpStatus.Text(settings, "split_tunnel_mode"), routes, fallbackDomains);
    }

    private static bool Flag(JsonElement json, string key) =>
        json.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.True;

    private static void AddRoutes(JsonElement settings, string key, string kind, List<RouteEntry> target)
    {
        if (!settings.TryGetProperty(key, out var items) || items.ValueKind != JsonValueKind.Array)
            return;
        foreach (var item in items.EnumerateArray())
        {
            var value = item.ValueKind == JsonValueKind.String ? item.GetString()! : WarpStatus.Text(item, "value");
            if (!string.IsNullOrWhiteSpace(value))
                target.Add(new RouteEntry(kind, value, WarpStatus.Text(item, "description")));
        }
    }

    private static void AddFallbackDomains(JsonElement settings, string key, List<FallbackDomainEntry> target)
    {
        if (!settings.TryGetProperty(key, out var items) || items.ValueKind != JsonValueKind.Array)
            return;
        foreach (var item in items.EnumerateArray())
        {
            var domain = item.ValueKind == JsonValueKind.String ? item.GetString()! : WarpStatus.Text(item, "domain");
            if (!string.IsNullOrWhiteSpace(domain))
                target.Add(new FallbackDomainEntry(domain, WarpStatus.Text(item, "description")));
        }
    }
}

public record WarpSnapshot(WarpStatus Status, WarpSettings Settings, bool ModeSwitchAllowed, IReadOnlyList<string> TrustedSsids);

public sealed partial class WarpClient(IWarpCommandRunner runner)
{
    public static readonly string[] Modes = ["warp+doh", "doh", "dot", "proxy", "warp", "warp+dot", "tunnel_only"];

    private Task<JsonElement> QueryAsync(CancellationToken token, params string[] arguments) => SendAsync(arguments, true, token);

    private async Task ExecuteAsync(CancellationToken token, params string[] arguments) => _ = await SendAsync(arguments, false, token);

    private async Task<JsonElement> SendAsync(string[] arguments, bool requireJson, CancellationToken cancellationToken)
    {
        var result = await runner.RunAsync(arguments, cancellationToken);
        JsonElement json = default;
        var response = string.IsNullOrWhiteSpace(result.Output) && result.ExitCode != 0 ? result.Error : result.Output;
        if (!string.IsNullOrWhiteSpace(response))
        {
            try
            {
                using var document = JsonDocument.Parse(response);
                json = document.RootElement.Clone();
            }
            catch (JsonException)
            {
                if (result.ExitCode == 0 && requireJson)
                    throw new WarpException("InvalidResponse", "WARP returned a response this version of Fluent could not read.");
            }
        }

        if (json.ValueKind == JsonValueKind.Object && json.TryGetProperty("error", out var error))
            throw new WarpException(WarpStatus.Text(json, "code", "CommandFailed"), error.ToString());
        if (result.ExitCode != 0)
            throw new WarpException("CommandFailed", string.IsNullOrWhiteSpace(result.Error)
                ? "WARP could not complete the command. Refresh to check the service."
                : result.Error.Trim());
        return json;
    }

    public async Task<WarpStatus> ReadStatusAsync(CancellationToken token = default)
    {
        var json = await QueryAsync(token, "status");
        if (json.ValueKind != JsonValueKind.Object || !json.TryGetProperty("status", out _))
            throw new WarpException("InvalidResponse", "WARP returned an unrecognized connection status.");
        return WarpStatus.Parse(json);
    }

    public async Task<WarpSnapshot> ReadSnapshotAsync(CancellationToken token = default, bool includeTrustedNetworks = true)
    {
        var status = await ReadStatusAsync(token);
        var settings = WarpSettings.Parse(await QueryAsync(token, "settings", "list"));
        var allowed = await QueryAsync(token, "settings", "mode-switch-allowed");
        string[] ssids = [];
        if (includeTrustedNetworks)
        {
            var networks = await QueryAsync(token, "trusted", "ssid", "list");
            if (networks.ValueKind != JsonValueKind.Array)
                throw new WarpException("InvalidResponse", "WARP returned an unrecognized trusted-network list.");
            ssids = networks.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToArray();
        }
        return new WarpSnapshot(status, settings,
            allowed.TryGetProperty("allowed", out var value) && value.ValueKind == JsonValueKind.True,
            ssids);
    }

    public async Task SetConnectedAsync(bool connect, CancellationToken token = default) =>
        await ExecuteAsync(token, connect ? "connect" : "disconnect");

    public async Task SetModeAsync(string mode, CancellationToken token = default)
    {
        if (!Modes.Contains(mode, StringComparer.Ordinal))
            throw new ArgumentException("Choose a supported WARP mode.");
        await ExecuteAsync(token, "mode", mode);
    }

    public async Task SetProtocolAsync(string protocol, CancellationToken token = default)
    {
        if (protocol is not ("MASQUE" or "WireGuard" or "Automatic"))
            throw new ArgumentException("Choose Automatic, MASQUE, or WireGuard.");
        if (protocol == "Automatic") await ExecuteAsync(token, "tunnel", "protocol", "reset");
        else await ExecuteAsync(token, "tunnel", "protocol", "set", protocol);
    }

    public async Task SetProxyPortAsync(double port, CancellationToken token = default)
    {
        if (!double.IsFinite(port) || port < 1 || port > 65535 || port != Math.Truncate(port))
            throw new ArgumentException("Enter a whole-number port from 1 to 65535.");
        await ExecuteAsync(token, "proxy", "port", ((int)port).ToString(CultureInfo.InvariantCulture));
    }

    public async Task SetTrustedNetworkAsync(string ssid, bool add, CancellationToken token = default)
    {
        ssid = ssid.Trim();
        if (string.IsNullOrWhiteSpace(ssid) || System.Text.Encoding.UTF8.GetByteCount(ssid) > 32 || ssid.Any(char.IsControl))
            throw new ArgumentException("Enter a Wi-Fi network name of up to 32 UTF-8 bytes.");
        await ExecuteAsync(token, "trusted", "ssid", add ? "add" : "remove", ssid);
    }

    public async Task SetNetworkBypassAsync(bool wifi, bool enabled, CancellationToken token = default) =>
        await ExecuteAsync(token, "trusted", wifi ? "wifi" : "ethernet", enabled ? "enable" : "disable");

    public async Task AddRouteAsync(string kind, string input, CancellationToken token = default)
    {
        var value = ValidateRoute(kind, input);
        await ExecuteAsync(token, "tunnel", kind == "Domain" ? "host" : "ip", kind == "IP range" && value.Contains('/') ? "add-range" : "add", value);
    }

    public async Task RemoveRouteAsync(RouteEntry route, CancellationToken token = default)
    {
        var value = ValidateRoute(route.Kind, route.Value);
        await ExecuteAsync(token, "tunnel", route.Kind == "Domain" ? "host" : "ip", route.Kind == "IP range" && value.Contains('/') ? "remove-range" : "remove", value);
    }

    public async Task EditRouteAsync(RouteEntry original, string kind, string input, CancellationToken token = default)
    {
        var value = ValidateRoute(kind, input);
        var originalKey = RouteKey(original.Kind, ValidateRoute(original.Kind, original.Value));
        var replacementKey = RouteKey(kind, value);
        if (originalKey == replacementKey) return;
        var settings = WarpSettings.Parse(await QueryAsync(token, "settings", "list"));
        if (!settings.Routes.Any(route => RouteKey(route.Kind, route.Value) == originalKey))
            throw new WarpException("RouteChanged", "This destination has changed. Refresh the list before editing it.");
        if (settings.Routes.Any(route => RouteKey(route.Kind, route.Value) == replacementKey))
            throw new ArgumentException("That destination already exists.");

        await AddRouteAsync(kind, value, token);
        try { await RemoveRouteAsync(original, token); }
        catch (Exception removalError)
        {
            try { await RemoveRouteAsync(new RouteEntry(kind, value, ""), CancellationToken.None); }
            catch (Exception rollbackError)
            {
                throw new WarpException("EditIncomplete", $"The replacement was added, but the original could not be removed: {removalError.Message} The replacement could not be removed again: {rollbackError.Message} Refresh to inspect both entries.");
            }
            throw;
        }
    }

    private static string RouteKey(string kind, string value)
    {
        if (kind == "Domain")
        {
            var wildcard = value.StartsWith("*.", StringComparison.Ordinal) ? "*." : "";
            var host = wildcard.Length > 0 ? value[2..] : value;
            return $"domain:{wildcard}{new IdnMapping().GetAscii(host.TrimEnd('.')).ToLowerInvariant()}";
        }
        var parts = value.Split('/');
        var bytes = IPAddress.Parse(parts[0]).GetAddressBytes();
        var prefix = parts.Length == 2 ? int.Parse(parts[1], CultureInfo.InvariantCulture) : bytes.Length * 8;
        for (var index = 0; index < bytes.Length; index++)
            bytes[index] &= (byte)(0xff << (8 - Math.Clamp(prefix - index * 8, 0, 8)));
        return $"ip:{Convert.ToHexString(bytes)}/{prefix}";
    }

    public async Task ResetRoutesAsync(CancellationToken token = default)
    {
        await ExecuteAsync(token, "tunnel", "host", "reset");
        await ExecuteAsync(token, "tunnel", "ip", "reset");
    }

    public async Task AddFallbackDomainAsync(string domain, CancellationToken token = default)
    {
        var value = ValidateRoute("Domain", domain);
        await ExecuteAsync(token, "dns", "fallback", "add", value);
    }

    public async Task RemoveFallbackDomainAsync(string domain, CancellationToken token = default)
    {
        var value = ValidateRoute("Domain", domain);
        await ExecuteAsync(token, "dns", "fallback", "remove", value);
    }

    public async Task ResetFallbackDomainsAsync(CancellationToken token = default) =>
        await ExecuteAsync(token, "dns", "fallback", "reset");

    public async Task RotateKeysAsync(CancellationToken token = default) =>
        await ExecuteAsync(token, "tunnel", "rotate-keys");

    public async Task<WarpNetworkInfo?> TryReadNetworkInfoAsync(CancellationToken token = default)
    {
        try
        {
            var json = await QueryAsync(token, "debug", "network");
            return json.ValueKind == JsonValueKind.Object ? WarpNetworkInfo.Parse(json) : null;
        }
        catch (WarpException) { return null; }
    }

    public async Task<WarpTunnelStats?> TryReadTunnelStatsAsync(CancellationToken token = default)
    {
        try
        {
            var json = await QueryAsync(token, "tunnel", "stats");
            return json.ValueKind == JsonValueKind.Object ? WarpTunnelStats.Parse(json) : null;
        }
        catch (WarpException) { return null; }
    }

    public static string ValidateRoute(string kind, string input)
    {
        var value = input.Trim();
        if (kind == "Domain")
        {
            var host = value.StartsWith("*.", StringComparison.Ordinal) ? value[2..] : value;
            if (Uri.CheckHostName(host) != UriHostNameType.Dns || value.Contains('/') || value.Contains(':') || value.Any(char.IsWhiteSpace))
                throw new ArgumentException("Enter a domain such as example.com, without a URL or path.");
            return value;
        }
        if (kind != "IP range")
            throw new ArgumentException("Choose Domain or IP range.");
        var parts = value.Split('/');
        if (parts.Length > 2 || !IPAddress.TryParse(parts[0], out var ip) || parts[0].Contains('%'))
            throw new ArgumentException("Enter an IPv4 or IPv6 address, optionally followed by a CIDR prefix.");
        if (parts.Length == 2 && (!int.TryParse(parts[1], out var prefix) || prefix < 0 || prefix > ip.GetAddressBytes().Length * 8))
            throw new ArgumentException("Enter a valid CIDR prefix for this IP address.");
        return value;
    }
}
