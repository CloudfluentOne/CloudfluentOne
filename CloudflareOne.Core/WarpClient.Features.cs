using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CloudflareOne.Core;

public sealed class WarpProfile
{
    public string RegistrationId { get; init; } = "";
    public string DeviceId { get; init; } = "";
    public string AccountType { get; init; } = "";
    public string License { get; init; } = "";
    public bool Managed { get; init; }
    public bool IsOrganization => Managed || AccountType is "team" or "teams" or "enterprise" or "zero_trust";
    public static WarpProfile Parse(JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.Object || !json.TryGetProperty("id", out _))
            throw new WarpException("InvalidResponse", "WARP did not return a registration.");
        var account = json.TryGetProperty("account", out var a) ? a : default;
        return new()
        {
            RegistrationId = WarpStatus.Text(json, "id"), DeviceId = WarpStatus.Text(json, "device_id"),
            AccountType = WarpStatus.Text(account, "type"), License = WarpStatus.Text(account, "license"),
            Managed = json.TryGetProperty("managed", out var m) && m.ValueKind == JsonValueKind.True
        };
    }
}

public record AccountDevice(string Id, string Name, string OperatingSystem, bool Active);
public record VirtualNetwork(string Id, string Name, bool Active);

public sealed partial class WarpClient
{
    public Task<JsonElement> ReadFeatureAsync(string feature, CancellationToken token = default) => feature switch
    {
        "registration" => QueryAsync(token, "registration", "show"),
        "devices" => QueryAsync(token, "registration", "devices"),
        "organization" => QueryAsync(token, "registration", "organization"),
        "vnets" => QueryAsync(token, "vnet"),
        "acceleration" => QueryAsync(token, "global-acceleration", "status"),
        "override" => QueryAsync(token, "override", "show"),
        "local-network" => QueryAsync(token, "override", "local-network", "show"),
        "protection" => QueryAsync(token, "uninstall-protection", "show"),
        "dex" => QueryAsync(token, "debug", "dex"),
        "posture" => QueryAsync(token, "debug", "posture"),
        "support" => QueryAsync(token, "settings", "support-url"),
        "policy" => QueryAsync(token, "settings", "list"),
        "tunnel" => QueryAsync(token, "tunnel", "stats"),
        "network" => QueryAsync(token, "debug", "network"),
        "dns-stats" => QueryAsync(token, "dns", "stats"),
        "dns-fallbacks" => QueryAsync(token, "dns", "default-fallbacks"),
        "targets" => QueryAsync(token, "target", "list", "--max-items", "250"),
        _ => throw new ArgumentException("Choose a supported information page.")
    };

    public Task SetDnsLoggingAsync(bool enabled, CancellationToken token = default) =>
        ExecuteAsync(token, "dns", "log", enabled ? "enable" : "disable");

    public Task SetFamiliesAsync(string mode, CancellationToken token = default)
    {
        if (mode is not ("off" or "malware" or "full")) throw new ArgumentException("Choose a Families protection level.");
        return ExecuteAsync(token, "dns", "families", mode);
    }

    public Task SetLicenseAsync(string license, CancellationToken token = default)
    {
        license = license.Trim();
        if (!Regex.IsMatch(license, "^[A-Za-z0-9-]{10,128}$")) throw new ArgumentException("Enter a valid WARP license key.");
        return ExecuteAsync(token, "registration", "license", license);
    }

    public Task RegisterAsync(string? organization, bool acceptedTerms, CancellationToken token = default)
    {
        if (!acceptedTerms) throw new ArgumentException("Review and accept Cloudflare's terms and privacy policy first.");
        var args = new List<string> { "--accept-tos", "registration", "new" };
        if (!string.IsNullOrWhiteSpace(organization))
        {
            organization = organization.Trim().ToLowerInvariant();
            if (!Regex.IsMatch(organization, "^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?$"))
                throw new ArgumentException("Enter the team name, without a URL or domain.");
            args.Add(organization);
        }
        return ExecuteAsync(token, args.ToArray());
    }

    public Task CompleteRegistrationAsync(string callback, CancellationToken token = default)
    {
        if (!Uri.TryCreate(callback, UriKind.Absolute, out var uri) || uri.Scheme != "com.cloudflare.warp"
            || !uri.Host.EndsWith(".cloudflareaccess.com", StringComparison.OrdinalIgnoreCase)
            || uri.AbsolutePath != "/auth" || uri.UserInfo.Length > 0 || uri.Fragment.Length > 0
            || !uri.Query.TrimStart('?').Split('&').Any(part => part.StartsWith("token=", StringComparison.Ordinal) && part.Length > 6))
            throw new ArgumentException("Paste the complete Cloudflare enrollment callback URL.");
        return ExecuteAsync(token, "registration", "token", callback);
    }

    public Task DeleteRegistrationAsync(CancellationToken token = default) => ExecuteAsync(token, "registration", "delete");
    public Task ReauthenticateAsync(CancellationToken token = default) => ExecuteAsync(token, "debug", "access-reauth");
    public Task UnlockAsync(string code, CancellationToken token = default)
    {
        if (!Regex.IsMatch(code.Trim(), "^[0-9]{7}$")) throw new ArgumentException("Enter the seven-digit administrator code.");
        return ExecuteAsync(token, "override", "unlock", code.Trim());
    }
    public Task SetLocalAccessAsync(bool enabled, CancellationToken token = default) =>
        ExecuteAsync(token, "override", "local-network", enabled ? "allow" : "stop");
    public Task SetVirtualNetworkAsync(string id, CancellationToken token = default)
    {
        if (!Guid.TryParse(id, out _)) throw new ArgumentException("Choose a virtual network returned by WARP.");
        return ExecuteAsync(token, "vnet", id);
    }
    public Task SetAccelerationAsync(string selection, CancellationToken token = default)
    {
        if (selection is not ("clear" or "anycast" or "global-acceleration")) throw new ArgumentException("Choose an endpoint selection.");
        return ExecuteAsync(token, "global-acceleration", "override", selection);
    }
    public Task AuthorizeUninstallAsync(string code, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Length > 256 || code.Any(char.IsWhiteSpace))
            throw new ArgumentException("Enter the device uninstall code supplied by your administrator.");
        return ExecuteAsync(token, "uninstall-protection", "unlock", "--device", code);
    }
    public Task SetEndpointAsync(string kind, string? value, CancellationToken token = default)
    {
        if (kind is not ("api" or "tunnel")) throw new ArgumentException("Choose an endpoint type.");
        if (string.IsNullOrWhiteSpace(value)) return ExecuteAsync(token, kind, "endpoint", "reset");
        value = value.Trim();
        if (kind == "api" ? !IPAddress.TryParse(value, out _) : !IPEndPoint.TryParse(value, out var endpoint) || endpoint.Port is < 1 or > 65535)
            throw new ArgumentException(kind == "api" ? "Enter an IP address." : "Enter an IP address and port.");
        return ExecuteAsync(token, kind, "endpoint", "set", value);
    }
    public async Task EditTrustedNetworkAsync(string original, string replacement, CancellationToken token = default)
    {
        replacement = replacement.Trim();
        if (string.IsNullOrWhiteSpace(replacement) || System.Text.Encoding.UTF8.GetByteCount(replacement) > 32 || replacement.Any(char.IsControl))
            throw new ArgumentException("Enter a Wi-Fi network name of up to 32 UTF-8 bytes.");
        if (original == replacement) return;
        var networks = await QueryAsync(token, "trusted", "ssid", "list");
        if (networks.ValueKind != JsonValueKind.Array)
            throw new WarpException("InvalidResponse", "WARP returned an unrecognized trusted-network list.");
        var ssids = networks.EnumerateArray().Select(x => x.GetString()).ToArray();
        if (!ssids.Contains(original, StringComparer.Ordinal))
            throw new WarpException("EntryChanged", "This trusted network changed. Refresh and try again.");
        if (ssids.Contains(replacement, StringComparer.Ordinal))
            throw new ArgumentException("That trusted network already exists.");
        await SetTrustedNetworkAsync(replacement, true, token);
        try { await SetTrustedNetworkAsync(original, false, token); }
        catch (Exception removal)
        {
            using var rollback = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            try { await SetTrustedNetworkAsync(replacement, false, rollback.Token); }
            catch (Exception failure) { throw new WarpException("EditIncomplete", $"Both networks may remain. Refresh before editing again. {removal.Message} Rollback: {failure.Message}"); }
            throw;
        }
    }

    public async Task EditFallbackAsync(string original, string replacement, CancellationToken token = default)
    {
        replacement = ValidateRoute("Domain", replacement);
        if (RouteKey("Domain", original) == RouteKey("Domain", replacement)) return;
        var settings = WarpSettings.Parse(await QueryAsync(token, "settings", "list"));
        if (!settings.FallbackDomains.Any(x => RouteKey("Domain", x.Domain) == RouteKey("Domain", original)))
            throw new WarpException("EntryChanged", "This fallback domain changed. Refresh and try again.");
        if (settings.FallbackDomains.Any(x => RouteKey("Domain", x.Domain) == RouteKey("Domain", replacement)))
            throw new ArgumentException("That fallback domain already exists.");
        await AddFallbackDomainAsync(replacement, token);
        try { await RemoveFallbackDomainAsync(original, token); }
        catch (Exception removal)
        {
            using var rollback = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            try { await RemoveFallbackDomainAsync(replacement, rollback.Token); }
            catch (Exception failure) { throw new WarpException("EditIncomplete", $"Both domains may remain. Refresh before editing again. {removal.Message} Rollback: {failure.Message}"); }
            throw;
        }
    }
}
