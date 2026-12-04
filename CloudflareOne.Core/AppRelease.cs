using System.Text.Json;

namespace CloudflareOne.Core;

public sealed record AppRelease(Version Version, Uri ReleaseUri)
{
    public bool IsNewerThan(Version installed) => Version > Normalize(installed);

    public static AppRelease Parse(JsonElement json, Uri feedUri)
    {
        ValidateUri(feedUri);
        if (json.ValueKind != JsonValueKind.Object || !json.TryGetProperty("version", out var value) || value.ValueKind != JsonValueKind.String
            || value.GetString() is not { Length: <= 32 } text
            || !System.Version.TryParse(text.TrimStart('v', 'V'), out var version) || version.Build < 0)
            throw new FormatException("The app update feed did not provide a stable version number.");
        if (!json.TryGetProperty("releaseUrl", out var link) || link.ValueKind != JsonValueKind.String
            || link.GetString() is not { Length: <= 2048 } url || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
            throw new FormatException("The app update feed did not provide a valid release page.");
        ValidateUri(uri);
        if (!uri.Host.Equals(feedUri.Host, StringComparison.OrdinalIgnoreCase))
            throw new FormatException("The app release page must use the configured update server.");
        return new(Normalize(version), uri);
    }

    private static Version Normalize(Version version) => new(version.Major, version.Minor, Math.Max(0, version.Build), Math.Max(0, version.Revision));
    private static void ValidateUri(Uri uri)
    {
        if (!uri.IsAbsoluteUri || uri.Scheme != "https" || !uri.IsDefaultPort || uri.UserInfo.Length > 0 || uri.Fragment.Length > 0)
            throw new FormatException("App updates require an HTTPS address without credentials or a fragment.");
    }
}
