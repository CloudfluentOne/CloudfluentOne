using CloudflareOne_Fluent.ViewModels;
using CloudflareOne_Fluent.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;

namespace CloudflareOne_Fluent;

public sealed partial class MainPage : Page
{
    private bool _initialized;
    private bool _syncingSelection;
    private readonly DispatcherTimer _feedbackTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    public MainPageViewModel ViewModel => App.ViewModel;

    public MainPage()
    {
        InitializeComponent();
        ErrorFeedback.RegisterPropertyChangedCallback(InfoBar.IsOpenProperty, Feedback_IsOpenChanged);
        PolicyFeedback.RegisterPropertyChangedCallback(InfoBar.IsOpenProperty, Feedback_IsOpenChanged);
        NoticeFeedback.RegisterPropertyChangedCallback(InfoBar.IsOpenProperty, Feedback_IsOpenChanged);
        _feedbackTimer.Tick += (_, _) =>
        {
            _feedbackTimer.Stop();
            ErrorFeedback.IsOpen = false;
            PolicyFeedback.IsOpen = false;
            NoticeFeedback.IsOpen = false;
        };
        Unloaded += (_, _) => _feedbackTimer.Stop();
        Navigation.SelectedItem = Navigation.MenuItems[0];
        Loaded += async (_, _) =>
        {
            if (ErrorFeedback.IsOpen || PolicyFeedback.IsOpen || NoticeFeedback.IsOpen)
                _feedbackTimer.Start();
            EnsureSettingsItemAutomation();
            (App.Window as MainWindow)?.UpdateBackButton(ContentFrame.CanGoBack);
            await InitializeAsync();
        };
    }

    internal async Task InitializeAsync()
    {
        if (_initialized) return;
        _initialized = true;
        await ViewModel.RefreshCommand.ExecuteAsync(null);
        await ViewModel.ReadStartupAsync();
    }

    private void Feedback_IsOpenChanged(DependencyObject source, DependencyProperty property)
    {
        if (source is not InfoBar { IsOpen: true }) return;
        _feedbackTimer.Stop();
        _feedbackTimer.Start();
    }

    private void Navigation_Loaded(object sender, RoutedEventArgs args) => EnsureSettingsItemAutomation();

    private void EnsureSettingsItemAutomation()
    {
        if (Navigation.SettingsItem is DependencyObject settingsItem)
        {
            AutomationProperties.SetName(settingsItem, "Settings");
            AutomationProperties.SetAutomationId(settingsItem, "NavSettings");
        }
    }

    private void Navigation_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (_syncingSelection) return;
        var tag = args.IsSettingsSelected
            ? "settings"
            : (args.SelectedItem as NavigationViewItem)?.Tag as string;
        NavigateContent(tag, args.RecommendedNavigationTransitionInfo, preserveBackStack: false);
    }

    private void Navigation_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (args.IsSettingsInvoked)
            NavigateContent("settings", args.RecommendedNavigationTransitionInfo, preserveBackStack: false);
        else if (args.InvokedItemContainer is NavigationViewItem { Tag: string tag })
            NavigateContent(tag, args.RecommendedNavigationTransitionInfo, preserveBackStack: false);
    }

    private void NavigateContent(string? tag, NavigationTransitionInfo? transition, bool preserveBackStack, object? parameter = null)
    {
        var target = tag switch
        {
            "network" => typeof(NetworkPage),
            "diagnostics" => typeof(DiagnosticsPage),
            "settings" => typeof(SettingsPage),
            "profile" => typeof(ProfilePage),
            _ => typeof(ConnectionPage)
        };
        if (ContentFrame.CurrentSourcePageType == target)
        {
            if (!preserveBackStack)
            {
                ContentFrame.BackStack.Clear();
                (App.Window as MainWindow)?.UpdateBackButton(false);
            }
            return;
        }
        ContentFrame.Navigate(target, parameter, transition);
        if (tag == "settings") _ = ViewModel.RefreshCommand.ExecuteAsync(null);
        if (!preserveBackStack)
        {
            ContentFrame.BackStack.Clear();
            (App.Window as MainWindow)?.UpdateBackButton(false);
        }
    }

    private void ContentFrame_Navigated(object sender, NavigationEventArgs e)
    {
        if (e.NavigationMode == NavigationMode.Back)
        {
            var tag = e.SourcePageType == typeof(NetworkPage) ? "network"
                : e.SourcePageType == typeof(DiagnosticsPage) ? "diagnostics"
                : e.SourcePageType == typeof(ConnectionPage) ? "connection"
                : e.SourcePageType == typeof(ProfilePage) ? "profile"
                : "settings";
            _syncingSelection = true;
            try
            {
                if (FindNavigationItem(tag) is { } item)
                    Navigation.SelectedItem = item;
            }
            finally { _syncingSelection = false; }
        }
        (App.Window as MainWindow)?.UpdateBackButton(ContentFrame.CanGoBack);
    }

    private object? FindNavigationItem(string? tag) => tag == "settings"
        ? Navigation.SettingsItem
        : Navigation.MenuItems.Concat(Navigation.FooterMenuItems)
            .OfType<NavigationViewItem>()
            .FirstOrDefault(item => item.Tag as string == tag);

    public void TogglePane() => Navigation.IsPaneOpen = !Navigation.IsPaneOpen;
    internal void SetWindowVisible(bool visible) => ContentFrame.CacheSize = visible ? 2 : 0;

    public bool GoBack()
    {
        if (!ContentFrame.CanGoBack) return false;
        ContentFrame.GoBack();
        return true;
    }

    public void SelectPage(string tag)
    {
        EnsureSettingsItemAutomation();
        if (FindNavigationItem(tag) is { } item)
        {
            if (Navigation.SelectedItem == item)
                NavigateContent(tag, null, preserveBackStack: false);
            Navigation.SelectedItem = item;
        }
    }

    public void DrillIntoSettings(string? section = null) => DrillIntoPage(typeof(SettingsPage), section);

    public void DrillIntoPage(Type pageType, object? parameter = null)
    {
        EnsureSettingsItemAutomation();
        if (ContentFrame.CurrentSourcePageType == pageType) return;
        _syncingSelection = true;
        try
        {
            if (pageType == typeof(OrganizationPage)) Navigation.SelectedItem = FindNavigationItem("profile");
            else if (pageType == typeof(DnsDiagnosticsPage)) Navigation.SelectedItem = FindNavigationItem("diagnostics");
            else if (Navigation.SettingsItem is not null)
                Navigation.SelectedItem = Navigation.SettingsItem;
        }
        finally { _syncingSelection = false; }
        ContentFrame.Navigate(pageType, parameter, new SlideNavigationTransitionInfo { Effect = SlideNavigationTransitionEffect.FromRight });
    }

    private void Notice_Closed(InfoBar sender, InfoBarClosedEventArgs args) => ViewModel.Notice = "";

    public static async Task<bool> ConfirmAsync(XamlRoot xamlRoot, ElementTheme theme, string title, object content, string primaryButtonText)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = xamlRoot,
            RequestedTheme = theme,
            Title = title,
            Content = content,
            PrimaryButtonText = primaryButtonText,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    public static async Task ConfirmRotateKeysAsync(XamlRoot xamlRoot, ElementTheme theme)
    {
        if (await ConfirmAsync(xamlRoot, theme, "Reset encryption keys?",
            "Generating a new key-pair keeps your current registration and may briefly interrupt an active connection.", "Reset keys"))
        {
            await App.ViewModel.RotateKeysCommand.ExecuteAsync(null);
        }
    }

    public static bool IsNotBusy(bool busy) => !busy;
    public static bool CanInteract(bool available, bool busy) => available && !busy;
    public static bool ModeMatches(ModeOption? mode, string value) => mode?.Value == value;
    public static string ConnectionGlyph(bool connected) => connected ? "\uE73E" : "\uE711";
    public static bool HasText(string text) => !string.IsNullOrWhiteSpace(text);
    public static Visibility BoolToVisibility(bool value) => value ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility InvertBoolToVisibility(bool value) => value ? Visibility.Collapsed : Visibility.Visible;
    public static InfoBarSeverity MaintenanceSeverity(int tone) => tone switch
    {
        1 => InfoBarSeverity.Success, 2 => InfoBarSeverity.Error, 3 => InfoBarSeverity.Warning, _ => InfoBarSeverity.Informational
    };
    public static Visibility IsOfflineBadgeVisibility(bool isConnected, bool isTransitioning) => !isConnected && !isTransitioning ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility FeedbackVisibility(bool error, bool policy, string notice) => error || policy || HasText(notice) ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility BusyVisibility(bool busy, bool transitioning) => busy || transitioning ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility EmptyVisibility(int count) => count == 0 ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility HasItemsVisibility(int count) => count > 0 ? Visibility.Visible : Visibility.Collapsed;
    public static bool HasSelection(bool available, object? selection) => available && selection is not null;
    public static bool CanAdd(bool available, string text) => available && !string.IsNullOrWhiteSpace(text);

    /// <summary>Formats a concise footer label for the installed WARP client version.</summary>
    public static string FormatVersionLabel(string version) =>
        string.IsNullOrWhiteSpace(version) ? "" : char.IsDigit(version[0]) ? $"WARP {version}" : version;

    /// <summary>Formats a descriptive screen-reader label for the WARP client version footer.</summary>
    public static string FormatVersionAccessibleName(string version) =>
        string.IsNullOrWhiteSpace(version) ? "WARP client version" : $"WARP client version {version}";
}
