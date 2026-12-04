using CloudflareOne_Fluent.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Windows.ApplicationModel.DataTransfer;
using CommunityToolkit.WinUI.Controls;
using Microsoft.UI.Xaml.Automation;

namespace CloudflareOne_Fluent.Views;

public sealed partial class ConnectionPage : Page
{
    private bool _loaded;
    public MainPageViewModel ViewModel => App.ViewModel;
    public ConnectionPage()
    {
        InitializeComponent();
        NavigationCacheMode = NavigationCacheMode.Enabled;
        Loaded += (_, _) => _loaded = true;
    }
    protected override void OnNavigatedTo(NavigationEventArgs args)
    {
        base.OnNavigatedTo(args);
        _ = ViewModel.CheckAppUpdatesAsync();
    }

    private void AppUpdateInfo_Closed(InfoBar sender, InfoBarClosedEventArgs args) => ViewModel.DismissAppUpdate();

    private async void ViewAppUpdate_Click(object sender, RoutedEventArgs args)
    {
        if (ViewModel.AppReleaseUri is not { } uri) return;
        try
        {
            if (!await Windows.System.Launcher.LaunchUriAsync(uri)) throw new InvalidOperationException("Windows could not open the update page.");
        }
        catch (Exception error)
        {
            System.Diagnostics.Trace.TraceWarning($"Opening the app update page failed: {error.GetType().Name}");
            ViewModel.ErrorMessage = "Windows could not open the update page. Please try again.";
            ViewModel.ErrorVisible = true;
        }
    }
    private async void ModeSelector_SelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (!_loaded || !ViewModel.CanChangeMode || ModeSelector.SelectedItem is not ModeOption mode || mode == ViewModel.SelectedMode) return;
        ViewModel.SelectedMode = mode;
        await ViewModel.ApplyModeCommand.ExecuteAsync(null);
    }

    private async void ConnectionErrorDetails_Click(object sender, RoutedEventArgs args)
    {
        if (ViewModel.ConnectionFailure is not { } failure) return;
        var content = new StackPanel { Spacing = 16 };
        content.Children.Add(new TextBlock { Text = failure.Description, TextWrapping = TextWrapping.Wrap });
        if (failure.Code.Length > 0)
        {
            var copy = new Button { Content = new SymbolIcon(Symbol.Copy) };
            AutomationProperties.SetName(copy, "Copy error code");
            AutomationProperties.SetAutomationId(copy, "CopyConnectionError");
            ToolTipService.SetToolTip(copy, "Copy error code");
            copy.Click += (_, _) =>
            {
                var data = new DataPackage();
                data.SetText(failure.Code);
                Clipboard.SetContent(data);
                ToolTipService.SetToolTip(copy, "Copied");
            };
            var code = new TextBlock { Text = failure.Code, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
            AutomationProperties.SetAutomationId(code, "ConnectionFailureCode");
            content.Children.Add(new SettingsCard { Header = "Error code", Description = code, Content = copy });
        }
        var help = new HyperlinkButton { Content = "Learn more", NavigateUri = failure.LearnMoreUri, HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(0) };
        AutomationProperties.SetAutomationId(help, "ConnectionErrorHelp");
        content.Children.Add(help);
        await new ContentDialog { XamlRoot = XamlRoot, RequestedTheme = ActualTheme, Title = failure.Title, Content = content, CloseButtonText = "Close" }.ShowAsync();
    }
}
