using System.ComponentModel;
using System.Runtime.InteropServices;
using CloudflareOne.Core;
using CloudflareOne_Fluent.ViewModels;
using CloudflareOne_Fluent.Services;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.Windows.System.Power;
using Windows.Graphics;
using Windows.Networking.Connectivity;
using Microsoft.Windows.Storage;
using Windows.UI.ViewManagement;

namespace CloudflareOne_Fluent;

public sealed partial class MainWindow : Window
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly DispatcherTimer _backgroundReleaseTimer = new() { Interval = TimeSpan.FromSeconds(10) };
    private readonly DispatcherTimer _environmentRefreshTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _pauseTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly BackgroundResourcePolicy _resourcePolicy = new();
    private readonly UISettings _uiSettings = new();
    private bool _usesLightTaskbar = UsesLightTaskbar();
    private bool _trayIconUpdateQueued;
    private string _trayIconAsset = "TrayIconConnecting.ico";
    private bool _quitting;
    private TrayFlyoutWindow? _trayFlyout;
    private readonly ApplicationDataContainer _windowPreferences = AppEnvironment.Data.LocalSettings;
    public MainPageViewModel ViewModel => App.ViewModel;
    public IRelayCommand ShowWindowCommand { get; }
    public IRelayCommand ToggleTrayFlyoutCommand { get; }
    public IRelayCommand DismissTrayFlyoutCommand { get; }
    public IRelayCommand QuitCommand { get; }
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();

    public MainWindow()
    {
        ShowWindowCommand = new RelayCommand(ShowWindow);
        ToggleTrayFlyoutCommand = new RelayCommand(ToggleTrayFlyout);
        DismissTrayFlyoutCommand = new RelayCommand(() => { SetResourceSaving(false); _trayFlyout?.Dismiss(); });
        QuitCommand = new RelayCommand(Quit);
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Standard;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        var scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        var workArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = (int)(640 * scale);
            presenter.PreferredMinimumHeight = (int)(500 * scale);
        }
        var width = Math.Min((int)(Math.Max(640, AppEnvironment.ReadSetting("WindowWidthDips") as double? ?? 1120) * scale), workArea.Width - 32);
        var height = Math.Min((int)(Math.Max(500, AppEnvironment.ReadSetting("WindowHeightDips") as double? ?? 720) * scale), workArea.Height - 32);
        var left = AppEnvironment.ReadSetting("WindowLeft") as int? ?? workArea.X + (workArea.Width - width) / 2;
        var top = AppEnvironment.ReadSetting("WindowTop") as int? ?? workArea.Y + (workArea.Height - height) / 2;
        AppWindow.MoveAndResize(new RectInt32(Math.Clamp(left, workArea.X, Math.Max(workArea.X, workArea.X + workArea.Width - width)),
            Math.Clamp(top, workArea.Y, Math.Max(workArea.Y, workArea.Y + workArea.Height - height)), width, height));
        if (AppEnvironment.ReadSetting("WindowMaximized") is true && AppWindow.Presenter is OverlappedPresenter savedPresenter) savedPresenter.Maximize();
        AppWindow.Changed += (_, args) =>
        {
            if (!args.DidSizeChange && !args.DidPositionChange && !args.DidPresenterChange) return;
            if (AppWindow.Presenter is not OverlappedPresenter current || current.State == OverlappedPresenterState.Minimized) return;
            _windowPreferences.Values["WindowMaximized"] = current.State == OverlappedPresenterState.Maximized;
            if (current.State != OverlappedPresenterState.Restored) return;
            var currentScale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
            _windowPreferences.Values["WindowWidthDips"] = AppWindow.Size.Width / currentScale;
            _windowPreferences.Values["WindowHeightDips"] = AppWindow.Size.Height / currentScale;
            _windowPreferences.Values["WindowLeft"] = AppWindow.Position.X;
            _windowPreferences.Values["WindowTop"] = AppWindow.Position.Y;
        };
        ApplyTheme();
        RootFrame.Navigate(typeof(MainPage));
        AppWindow.Changed += (_, args) =>
        {
            if (args.DidVisibilityChange || args.DidPresenterChange || args.DidSizeChange)
                UpdateWindowVisibility();
        };
        InitializeTrayIcon();
        _uiSettings.ColorValuesChanged += SystemColorsChanged;
        ViewModel.PropertyChanged += UpdateTray;
        ViewModel.ConnectionStatusChanged += ConnectionStatusChanged;
        ViewModel.OperationFailed += OperationFailed;
        _pauseTimer.Tick += async (_, _) => await ViewModel.ResumePauseIfDueAsync();
        _timer.Tick += async (_, _) => await ViewModel.PollAsync(isForeground: _trayFlyout?.IsOpen == true);
        _timer.Start();
        _environmentRefreshTimer.Tick += async (_, _) =>
        {
            _environmentRefreshTimer.Stop();
            if (_quitting) return;
            _backgroundReleaseTimer.Stop();
            SetResourceSaving(false);
            await ViewModel.RefreshCommand.ExecuteAsync(null);
            if (!_quitting) UpdatePollingInterval();
        };
        NetworkInformation.NetworkStatusChanged += NetworkStatusChanged;
        PowerManager.SystemSuspendStatusChanged += SuspendStatusChanged;
        _backgroundReleaseTimer.Tick += (_, _) =>
        {
            _backgroundReleaseTimer.Stop();
            if (_quitting || ViewModel.IsMainWindowVisible || _trayFlyout?.IsOpen == true) return;
            if (ViewModel.IsBusy || ViewModel.IsTransitioning || ViewModel.MaintenanceRunning
                || GetForegroundWindow() == TrayIcon.TrayIcon?.WindowHandle
                || Root.XamlRoot is { } root && VisualTreeHelper.GetOpenPopupsForXamlRoot(root).Any(popup => popup.IsOpen))
            {
                _backgroundReleaseTimer.Start();
                return;
            }
            _trayFlyout?.CloseForExit();
            _trayFlyout = null;
            SystemBackdrop = null;
            SetResourceSaving(true);
        };
        AppWindow.Closing += (_, args) =>
        {
            args.Cancel = true;
            if (_quitting) return;
            if (ViewModel.CloseToTray && TrayIcon.IsCreated)
            {
                AppWindow.Hide();
                App.Notifications.MinimizedToTray();
            }
            else Quit();
        };
    }

    internal Task InitializeAsync() => ((MainPage)RootFrame.Content).InitializeAsync();

    internal bool TryStartInTray()
    {
        if (!TrayIcon.IsCreated) return false;
        Bindings.Update();
        AppWindow.Hide();
        UpdateWindowVisibility();
        return true;
    }

    private void NetworkStatusChanged(object sender) => QueueEnvironmentRefresh();

    private void ConnectionStatusChanged(WarpStatus status, string? mode) => App.Notifications.Observe(status, mode, ViewModel.IsPaused, ViewModel.PauseDescription);
    private void OperationFailed(string code, bool connectionError) => App.Notifications.ReportError(code, connectionError);

    private void SuspendStatusChanged(object? sender, object args)
    {
        if (PowerManager.SystemSuspendStatus is SystemSuspendStatus.AutoResume or SystemSuspendStatus.ManualResume)
        {
            DispatcherQueue.TryEnqueue(async () => await ViewModel.ResumePauseIfDueAsync());
            QueueEnvironmentRefresh();
        }
    }

    private void QueueEnvironmentRefresh() => DispatcherQueue.TryEnqueue(() =>
    {
        if (_quitting) return;
        if (!_environmentRefreshTimer.IsEnabled) _environmentRefreshTimer.Start();
    });

    private void InitializeTrayIcon(int attempt = 0)
    {
        try
        {
            TrayIcon.TrayIcon?.TryRemove();
            TrayIcon.ForceCreate(enablesEfficiencyMode: false);
            QueueTrayIconUpdate();
            if (TrayIcon.TrayIcon is { } nativeIcon)
            {
                nativeIcon.ToolTip = ViewModel.TrayTooltip;
                nativeIcon.MessageWindow.KeyboardEventReceived += TrayKeyboardEvent;
            }
        }
        catch (InvalidOperationException) when (attempt < 3)
        {
            var retry = DispatcherQueue.CreateTimer();
            retry.Interval = TimeSpan.FromMilliseconds(500 * (attempt + 1));
            retry.IsRepeating = false;
            retry.Tick += (_, _) =>
            {
                if (!_quitting && !TrayIcon.IsCreated)
                    InitializeTrayIcon(attempt + 1);
            };
            retry.Start();
        }
        catch (InvalidOperationException) { }
    }

    private void UpdateTray(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(MainPageViewModel.IsPaused))
        {
            if (ViewModel.IsPaused) _pauseTimer.Start(); else _pauseTimer.Stop();
        }
        if (args.PropertyName is nameof(MainPageViewModel.Status) or nameof(MainPageViewModel.IsConnected)
            or nameof(MainPageViewModel.IsTransitioning) or nameof(MainPageViewModel.HasConnectionFailure))
            QueueTrayIconUpdate();
        if (args.PropertyName is nameof(MainPageViewModel.IsTransitioning) or nameof(MainPageViewModel.IsBusy) or nameof(MainPageViewModel.MaintenanceRunning))
            UpdatePollingInterval();
        if (args.PropertyName == nameof(MainPageViewModel.ThemeIndex))
            ApplyTheme();
        if (args.PropertyName is nameof(MainPageViewModel.Status) or nameof(MainPageViewModel.TrayTooltip))
        {
            TrayIcon.ToolTipText = ViewModel.TrayTooltip;
            if (TrayIcon.TrayIcon is { } nativeIcon) nativeIcon.ToolTip = ViewModel.TrayTooltip;
        }
    }

    private static bool UsesLightTaskbar()
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("SystemUsesLightTheme") is not int value || value != 0;
    }

    private void SystemColorsChanged(UISettings sender, object args) => DispatcherQueue.TryEnqueue(() =>
    {
        if (_quitting) return;
        _usesLightTaskbar = UsesLightTaskbar();
        QueueTrayIconUpdate();
    });

    private void QueueTrayIconUpdate()
    {
        if (_quitting || _trayIconUpdateQueued) return;
        _trayIconUpdateQueued = DispatcherQueue.TryEnqueue(() =>
        {
            _trayIconUpdateQueued = false;
            if (_quitting) return;
            var asset = TrayIconAppearance.GetAssetName(ViewModel.Status, ViewModel.IsConnected,
                ViewModel.IsTransitioning, ViewModel.HasConnectionFailure, _usesLightTaskbar);
            if (_trayIconAsset == asset) return;
            _trayIconAsset = asset;
            TrayIcon.IconSource = new BitmapImage(new Uri($"ms-appx:///Assets/{asset}"));
        });
    }

    private void ApplyTheme()
    {
        Root.RequestedTheme = ViewModel.ThemeIndex switch { 1 => ElementTheme.Light, 2 => ElementTheme.Dark, _ => ElementTheme.Default };
        AppWindow.TitleBar.PreferredTheme = ViewModel.ThemeIndex switch { 1 => TitleBarTheme.Light, 2 => TitleBarTheme.Dark, _ => TitleBarTheme.UseDefaultAppMode };
    }

    private void UpdateWindowVisibility()
    {
        var visible = AppWindow.IsVisible && AppWindow.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Minimized };
        if (visible) SetResourceSaving(false);
        ViewModel.IsMainWindowVisible = visible;
        if (!visible && ViewModel.DnsLogging) _ = ViewModel.StopDnsLoggingAsync();
        (RootFrame.Content as MainPage)?.SetWindowVisible(visible);
        if (visible) RestoreMainContent();
        UpdatePollingInterval();
    }

    private void RestoreMainContent()
    {
        SystemBackdrop ??= new MicaBackdrop();
        (RootFrame.Content as MainPage)?.SetWindowVisible(true);
    }

    internal void UpdatePollingInterval()
    {
        var visible = ViewModel.IsMainWindowVisible || _trayFlyout?.IsOpen == true;
        if (visible || ViewModel.IsBusy || ViewModel.IsTransitioning || ViewModel.MaintenanceRunning) SetResourceSaving(false);
        if (visible) _backgroundReleaseTimer.Stop();
        else if (!_backgroundReleaseTimer.IsEnabled) _backgroundReleaseTimer.Start();
        _timer.Interval = ViewModel.IsTransitioning
            ? TimeSpan.FromMilliseconds(visible ? 250 : 1000)
            : TimeSpan.FromSeconds(visible ? 5 : 30);
    }

    private void ToggleTrayFlyout()
    {
        if (_quitting || TrayIcon.TrayIcon is not { } icon) return;
        SetResourceSaving(false);
        _trayFlyout ??= new TrayFlyoutWindow(this);
        _trayFlyout.Toggle(TrayFlyoutPlacement.GetIconBounds(icon.Id, icon.WindowHandle));
    }

    private void TrayKeyboardEvent(object? sender, H.NotifyIcon.Core.MessageWindow.KeyboardEventReceivedEventArgs args)
    {
        if (args.KeyboardEvent == H.NotifyIcon.Core.KeyboardEvent.KeySelect)
            DispatcherQueue.TryEnqueue(ToggleTrayFlyout);
        else if (args.KeyboardEvent == H.NotifyIcon.Core.KeyboardEvent.ContextMenu && TrayIcon.TrayIcon is { } icon)
        {
            SetResourceSaving(false);
            _trayFlyout?.Dismiss();
            var rect = TrayFlyoutPlacement.GetIconBounds(icon.Id, icon.WindowHandle);
            TrayIcon.ShowContextMenu(new System.Drawing.Point(rect.X, rect.Y));
        }
    }

    public void ShowWindow()
    {
        ViewModel.IsMainWindowVisible = true;
        SetResourceSaving(false);
        _trayFlyout?.Dismiss();
        RestoreMainContent();
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter) presenter.Restore();
        AppWindow.Show();
        Activate();
        UpdatePollingInterval();
        _ = ViewModel.RefreshCommand.ExecuteAsync(null);
    }

    private void SetResourceSaving(bool enabled)
    {
        try { _resourcePolicy.Apply(enabled); }
        catch (Win32Exception error) { System.Diagnostics.Trace.TraceWarning($"Background resource policy could not be applied: {error.Message}"); }
    }
    private void AppTitleBar_PaneToggleRequested(TitleBar sender, object args) => (RootFrame.Content as MainPage)?.TogglePane();
    private void AppTitleBar_BackRequested(TitleBar sender, object args) => (RootFrame.Content as MainPage)?.GoBack();
    public void UpdateBackButton(bool canGoBack)
    {
        AppTitleBar.IsBackButtonVisible = canGoBack;
        AppTitleBar.IsBackButtonEnabled = canGoBack;
    }
    public void NavigatePrimary(string tag) => (RootFrame.Content as MainPage)?.SelectPage(tag);
    public void OpenConnectionSettings() => (RootFrame.Content as MainPage)?.DrillIntoSettings("connection");
    public void OpenSettingsSubPage(Type pageType) => (RootFrame.Content as MainPage)?.DrillIntoPage(pageType);
    public void GoBack() => (RootFrame.Content as MainPage)?.GoBack();
    private void BackAccelerator_Invoked(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args)
        => args.Handled = (RootFrame.Content as MainPage)?.GoBack() == true;
    private void Root_PointerPressed(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        if (e.GetCurrentPoint(null).Properties.IsXButton1Pressed && (RootFrame.Content as MainPage)?.GoBack() == true)
            e.Handled = true;
    }
    public void Quit() => _ = QuitAsync();

    private async Task QuitAsync()
    {
        if (_quitting) return;
        _quitting = true;
        _timer.Stop();
        _backgroundReleaseTimer.Stop();
        _environmentRefreshTimer.Stop();
        _pauseTimer.Stop();
        await ViewModel.StopDnsLoggingAsync();
        if (ViewModel.DnsLogging || !await ViewModel.DisconnectForQuitAsync())
        {
            _quitting = false;
            _timer.Start();
            if (ViewModel.IsPaused) _pauseTimer.Start();
            ShowWindow();
            return;
        }
        _uiSettings.ColorValuesChanged -= SystemColorsChanged;
        NetworkInformation.NetworkStatusChanged -= NetworkStatusChanged;
        PowerManager.SystemSuspendStatusChanged -= SuspendStatusChanged;
        _trayFlyout?.CloseForExit();
        ViewModel.PropertyChanged -= UpdateTray;
        ViewModel.ConnectionStatusChanged -= ConnectionStatusChanged;
        ViewModel.OperationFailed -= OperationFailed;
        ViewModel.Dispose();
        TrayIcon.Dispose();
        App.Notifications.Dispose();
        Application.Current.Exit();
    }
}
