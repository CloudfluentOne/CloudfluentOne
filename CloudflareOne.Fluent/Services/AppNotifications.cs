using System.Diagnostics;
using System.Runtime.InteropServices;
using CloudflareOne.Core;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;

namespace CloudflareOne_Fluent.Services;

internal sealed class AppNotifications : IDisposable
{
    private readonly NotificationState _state = new();
    private Action? _restoreWindow;
    private bool _registered;
    private string _lastPauseDescription = "";

    internal void Register(Action restoreWindow)
    {
        if (!AppNotificationManager.IsSupported()) return;
        _restoreWindow = restoreWindow;
        AppNotificationManager.Default.NotificationInvoked += NotificationInvoked;
        try
        {
            AppNotificationManager.Default.Register();
            _registered = true;
        }
        catch (COMException error)
        {
            AppNotificationManager.Default.NotificationInvoked -= NotificationInvoked;
            Trace.TraceWarning($"App notification registration failed: {error.HResult:X8}");
        }
    }

    private void NotificationInvoked(AppNotificationManager sender, AppNotificationActivatedEventArgs args) => _restoreWindow?.Invoke();

    internal void Observe(WarpStatus status, string? mode, bool paused = false, string pauseDescription = "")
    {
        var message = _state.Observe(status, mode);
        if (paused)
        {
            if (_lastPauseDescription == pauseDescription) return;
            _lastPauseDescription = pauseDescription;
            Show(new("WARP is paused", pauseDescription, "connection"));
        }
        else { _lastPauseDescription = ""; Show(message); }
    }
    internal void ReportError(string code, bool connectionError) => Show(_state.ReportError(code, connectionError));
    internal void MinimizedToTray() => Show(_state.MinimizedToTray());

    private void Show(NotificationMessage? message)
    {
        if (message is null || !_registered) return;
        try
        {
            if (AppNotificationManager.Default.Setting != AppNotificationSetting.Enabled) return;
            var notification = new AppNotificationBuilder()
                .AddArgument("action", "restore")
                .AddText(message.Title)
                .AddText(message.Body)
                .SetTag(message.Tag)
                .SetGroup("status")
                .BuildNotification();
            notification.Expiration = DateTimeOffset.Now.AddMinutes(message.Tag == "tray" ? 1 : 5);
            AppNotificationManager.Default.Show(notification);
        }
        catch (COMException error)
        {
            Trace.TraceWarning($"App notification delivery failed: {error.HResult:X8}");
        }
    }

    public void Dispose()
    {
        if (!_registered) return;
        AppNotificationManager.Default.NotificationInvoked -= NotificationInvoked;
        try { AppNotificationManager.Default.Unregister(); }
        catch (COMException error) { Trace.TraceWarning($"App notification unregistration failed: {error.HResult:X8}"); }
        _registered = false;
        _restoreWindow = null;
    }
}
