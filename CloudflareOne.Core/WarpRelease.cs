namespace CloudflareOne.Core;

public sealed record WarpRelease(Version Version, Uri DownloadUri)
{
    public static Uri StableDownloadUri { get; } = new("https://downloads.cloudflareclient.com/v1/download/windows/ga");
    public static Uri ReleaseNotesUri { get; } = new("https://developers.cloudflare.com/cloudflare-one/team-and-resources/devices/cloudflare-one-client/download/#windows");

    public static WarpRelease FromDownloadUri(Uri uri)
    {
        const string prefix = "/v1/download/windows/version/";
        if (!uri.IsAbsoluteUri || uri.Scheme != "https" || uri.Host != "downloads.cloudflareclient.com"
            || !uri.IsDefaultPort || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0
            || !uri.AbsolutePath.StartsWith(prefix, StringComparison.Ordinal)
            || !System.Version.TryParse(uri.AbsolutePath[prefix.Length..], out var version)
            || version.Major < 2000 || version.Build < 0 || version.Revision < 0)
            throw new FormatException("Cloudflare did not return a recognized Windows stable installer. Open Release notes to check the download manually.");
        return new(version, uri);
    }

    public static Version NormalizeInstalledVersion(string value)
    {
        if (!System.Version.TryParse(value, out var version) || version.Build < 0 || version.Revision < 0)
            throw new FormatException("The installed WARP version could not be compared with the stable release.");
        return version.Major is >= 20 and < 100
            ? new(version.Major + 2000, version.Minor, version.Build, version.Revision) : version;
    }

    public bool IsNewerThan(string installed) => Version > NormalizeInstalledVersion(installed);
}
