using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Windows.Storage;
using Windows.ApplicationModel;

namespace CloudflareOne_Fluent.Services;

internal static class AppEnvironment
{
    internal static object? ReadSetting(string name)
    {
        var values = Data.LocalSettings.Values;
        return values.ContainsKey(name) ? values[name] : null;
    }

    internal static bool IsPortable { get; } = ReadPortableState();
    internal static ApplicationData Data { get; } = IsPortable
        ? ApplicationData.GetForUnpackaged("GID", "CloudfluentOne")
        : ApplicationData.GetDefault();
    internal static string Version => IsPortable
        ? typeof(App).Assembly.GetName().Version?.ToString() ?? "Unknown"
        : $"{Package.Current.Id.Version.Major}.{Package.Current.Id.Version.Minor}.{Package.Current.Id.Version.Build}.{Package.Current.Id.Version.Revision}";

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern int GetCurrentPackageFullName(ref uint length, nint name);

    private static bool ReadPortableState()
    {
        uint length = 0;
        return GetCurrentPackageFullName(ref length, 0) switch
        {
            15700 => true, // APPMODEL_ERROR_NO_PACKAGE
            122 => false, // ERROR_INSUFFICIENT_BUFFER: a package identity exists.
            var error => throw new Win32Exception(error)
        };
    }
}
