using System.Text.Json;

namespace CloudflareOne.Core;

public sealed record WarpConnectionFailure(string Title, string Description, string Code, Uri LearnMoreUri)
{
    public string Summary => Code switch
    {
        "CF_DNS_LOOKUP_FAILURE" => "WARP could not resolve DNS names on this network.",
        "CF_DNS_PROXY_FAILURE" => "Another app is using the DNS port WARP needs.",
        _ => "WARP could not verify the connection."
    };
    private const string HelpPage = "https://developers.cloudflare.com/cloudflare-one/team-and-resources/devices/cloudflare-one-client/troubleshooting/client-errors/";

    internal static string ReadCode(JsonElement reason, int depth = 0)
    {
        if (depth > 4) return "";
        if (reason.ValueKind == JsonValueKind.String) return NormalizeCode(reason.GetString() ?? "");
        if (reason.ValueKind != JsonValueKind.Object) return "";
        var fields = reason.EnumerateObject().ToArray();
        if (fields.Length != 1) return "";
        var code = NormalizeCode(fields[0].Name);
        return code.Length > 0 ? code : ReadCode(fields[0].Value, depth + 1);
    }

    private static string NormalizeCode(string code) => code switch
    {
        "DNSLookupFailed" or "DnsLookupFailure" or "CF_DNS_LOOKUP_FAILURE" => "CF_DNS_LOOKUP_FAILURE",
        "Port53Bound" or "DnsProxyFailure" or "CF_DNS_PROXY_FAILURE" => "CF_DNS_PROXY_FAILURE",
        "CF_CONNECTIVITY_FAILURE_UNKNOWN" => "CF_CONNECTIVITY_FAILURE_UNKNOWN",
        _ => ""
    };

    internal static WarpConnectionFailure Create(string reason, string code)
    {
        code = NormalizeCode(code.Length > 0 ? code : reason);
        var (title, description) = code switch
        {
            "CF_DNS_LOOKUP_FAILURE" => ("DNS lookup failure",
                "WARP could not resolve hostnames through its local DNS proxy. Check your network's DNS connection, then retry. If this is a managed device, contact your administrator."),
            "CF_DNS_PROXY_FAILURE" => ("DNS proxy unavailable",
                "Another app may be using the DNS port WARP needs. Check for other DNS or VPN software, then retry the connection."),
            _ => ("Unable to connect",
                "WARP could not verify the connection. Check your Internet connection and any network sign-in page, then retry. If the problem continues, collect diagnostics for support.")
        };
        if (code.Length == 0)
            code = reason == "ConnectivityCheckFailed" ? "CF_CONNECTIVITY_FAILURE_UNKNOWN"
                : reason.Length is > 0 and <= 80 && reason.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') ? reason : "";
        return new(title, description, code, new Uri(HelpPage + (code.StartsWith("CF_", StringComparison.Ordinal) ? "#" + code.ToLowerInvariant() : "")));
    }
}
