using System.Globalization;
using CloudflareOne_Fluent.ViewModels;
using CloudflareOne_Fluent.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;

namespace CloudflareOne_Fluent.Views;

public sealed partial class SettingsPage : Page
{
    private async void CheckAppUpdates_Click(object sender, RoutedEventArgs args) => await ViewModel.CheckAppUpdatesAsync(manual: true);
    private bool _loaded;
    private readonly DispatcherTimer _maintenanceFeedbackTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly DispatcherTimer _appUpdateFeedbackTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private string? _pendingSection;
    public MainPageViewModel ViewModel => App.ViewModel;

    public SettingsPage()
    {
        InitializeComponent();
        NavigationCacheMode = NavigationCacheMode.Enabled;
        AppUpdateFeedback.RegisterPropertyChangedCallback(InfoBar.IsOpenProperty, (_, _) =>
        {
            _appUpdateFeedbackTimer.Stop();
            if (AppUpdateFeedback.IsOpen) _appUpdateFeedbackTimer.Start();
        });
        _appUpdateFeedbackTimer.Tick += (_, _) =>
        {
            _appUpdateFeedbackTimer.Stop();
            AppUpdateFeedback.IsOpen = false;
        };
        Unloaded += (_, _) => _appUpdateFeedbackTimer.Stop();
        MaintenanceFeedback.RegisterPropertyChangedCallback(InfoBar.IsOpenProperty, (_, _) =>
        {
            _maintenanceFeedbackTimer.Stop();
            if (MaintenanceFeedback.IsOpen) _maintenanceFeedbackTimer.Start();
        });
        _maintenanceFeedbackTimer.Tick += (_, _) =>
        {
            _maintenanceFeedbackTimer.Stop();
            MaintenanceFeedback.IsOpen = false;
        };
        Unloaded += (_, _) => _maintenanceFeedbackTimer.Stop();
        Loaded += (_, _) =>
        {
            _loaded = true;
            if (MaintenanceFeedback.IsOpen) _maintenanceFeedbackTimer.Start();
            if (AppUpdateFeedback.IsOpen) _appUpdateFeedbackTimer.Start();
            ScrollPendingSection();
        };
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel.ReadMaintenanceState();
        _pendingSection = e.Parameter as string;
        if (_loaded)
        {
            if (_pendingSection is not null)
                ScrollPendingSection();
            else if (e.NavigationMode == NavigationMode.New)
                PageScroll.ChangeView(null, 0, null, true);
        }
    }

    private void ScrollPendingSection()
    {
        if (_pendingSection != "connection") return;
        _pendingSection = null;
        DispatcherQueue.TryEnqueue(() => ConnectionSection.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.0 }));
    }

    private async void SettingsModeSelector_SelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (!_loaded || !ViewModel.CanChangeMode || SettingsModeSelector.SelectedItem is not ModeOption mode || mode == ViewModel.SelectedMode) return;
        ViewModel.SelectedMode = mode;
        await ViewModel.ApplyModeCommand.ExecuteAsync(null);
    }

    private async void ProtocolSelector_SelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (!_loaded || !ViewModel.CanConfigure || ProtocolSelector.SelectedItem is not string protocol || protocol == ViewModel.SelectedProtocol) return;
        ViewModel.SelectedProtocol = protocol;
        await ViewModel.ApplyProtocolCommand.ExecuteAsync(null);
    }

    private async void EditProxyPort_Click(object sender, RoutedEventArgs args)
    {
        ViewModel.ProxyPort = double.NaN;
        var port = new NumberBox
        {
            Header = "Port",
            PlaceholderText = "1–65535",
            Minimum = 1,
            Maximum = 65535,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Hidden
        };
        AutomationProperties.SetName(port, "New proxy port");
        AutomationProperties.SetAutomationId(port, "ProxyPort");
        var validationBar = new InfoBar
        {
            Severity = InfoBarSeverity.Error,
            IsClosable = false,
            IsOpen = false,
            Message = "Enter a whole-number port from 1 to 65535."
        };
        var content = new StackPanel { Spacing = 8 };
        content.Children.Add(new TextBlock { Text = "The current port is unavailable. Enter a new port to apply.", TextWrapping = TextWrapping.Wrap });
        content.Children.Add(port);
        content.Children.Add(validationBar);

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = "Edit proxy port",
            Content = content,
            PrimaryButtonText = "Save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = false
        };

        void Validate(string? rawText)
        {
            var trimmed = rawText?.Trim() ?? "";
            if (trimmed.Length == 0)
            {
                ViewModel.ProxyPort = double.NaN;
                dialog.IsPrimaryButtonEnabled = false;
                validationBar.IsOpen = false;
                return;
            }
            if (int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                && parsed is >= 1 and <= 65535)
            {
                ViewModel.ProxyPort = parsed;
                dialog.IsPrimaryButtonEnabled = ViewModel.CanApplyProxyPort;
                validationBar.IsOpen = false;
            }
            else
            {
                ViewModel.ProxyPort = double.NaN;
                dialog.IsPrimaryButtonEnabled = false;
                validationBar.IsOpen = true;
            }
        }

        port.Loaded += (_, _) =>
        {
            if (FindDescendant<TextBox>(port) is { } inputBox)
                inputBox.TextChanged += (_, _) => Validate(inputBox.Text);
        };
        port.ValueChanged += (_, _) =>
        {
            var raw = double.IsFinite(port.Value)
                ? port.Value.ToString(CultureInfo.InvariantCulture)
                : port.Text;
            Validate(raw);
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            await ViewModel.ApplyProxyPortCommand.ExecuteAsync(null);
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) return match;
            if (FindDescendant<T>(child) is { } nested) return nested;
        }
        return null;
    }

    private async void BypassWifi_Toggled(object sender, RoutedEventArgs args)
    {
        if (!_loaded || !ViewModel.CanConfigure || BypassWifi.IsOn == ViewModel.DisableOnWifi) return;
        ViewModel.DisableOnWifi = BypassWifi.IsOn;
        await ViewModel.ApplyNetworkBypassCommand.ExecuteAsync(null);
    }

    private async void StartupToggle_Toggled(object sender, RoutedEventArgs args)
    {
        if (!_loaded || StartupToggle.IsOn == ViewModel.StartupEnabled) return;
        if (ViewModel.StartupAvailable && !ViewModel.ToggleStartupCommand.IsRunning)
            await ViewModel.ToggleStartupCommand.ExecuteAsync(null);
        StartupToggle.IsOn = ViewModel.StartupEnabled;
    }

    private async void BypassEthernet_Toggled(object sender, RoutedEventArgs args)
    {
        if (!_loaded || !ViewModel.CanConfigure || BypassEthernet.IsOn == ViewModel.DisableOnEthernet) return;
        ViewModel.DisableOnEthernet = BypassEthernet.IsOn;
        await ViewModel.ApplyNetworkBypassCommand.ExecuteAsync(null);
    }

    private void TrustedNetworks_Click(object sender, RoutedEventArgs args) =>
        ((MainWindow)App.Window).OpenSettingsSubPage(typeof(TrustedNetworksPage));

    private void SplitTunnel_Click(object sender, RoutedEventArgs args) =>
        ((MainWindow)App.Window).OpenSettingsSubPage(typeof(SplitTunnelPage));

    private void FallbackDomains_Click(object sender, RoutedEventArgs args) =>
        ((MainWindow)App.Window).OpenSettingsSubPage(typeof(FallbackDomainsPage));

    private async void Families_Click(object sender, RoutedEventArgs args) => await ActionDialogs.ChoiceAsync(this,
        "1.1.1.1 for Families", "Protection level", ["Off", "Block malware", "Block malware and adult content"],
        index => ViewModel.SetFamiliesAsync(new[] { "off", "malware", "full" }[index]));

    private async void CheckWarpUpdates_Click(object sender, RoutedEventArgs args) => await ViewModel.CheckWarpUpdatesAsync();

    private async void Feedback_Click(object sender, RoutedEventArgs args) =>
        await Windows.System.Launcher.LaunchUriAsync(new Uri("https://example.com"));

    private async void InstallWarp_Click(object sender, RoutedEventArgs args)
    {
        if (await MainPage.ConfirmAsync(XamlRoot, ActualTheme, ViewModel.WarpInstalled ? "Update Cloudflare WARP?" : "Install Cloudflare WARP?",
            "Download Cloudflare's latest stable installer and open Windows Installer. You may be asked for administrator permission. Installing or updating WARP can interrupt your network connection.",
            ViewModel.WarpInstalled ? "Update" : "Install"))
            await ViewModel.InstallWarpAsync();
    }

    private async void UninstallWarp_Click(object sender, RoutedEventArgs args)
    {
        if (await MainPage.ConfirmAsync(XamlRoot, ActualTheme, "Uninstall Cloudflare WARP?",
            "Windows Installer will remove Cloudflare WARP and its connection service. Cloudfluent One will remain installed, but it cannot connect without WARP. Your network connection may be interrupted. Organization uninstall protection remains in effect.", "Uninstall"))
            await ViewModel.UninstallWarpAsync();
    }


}
