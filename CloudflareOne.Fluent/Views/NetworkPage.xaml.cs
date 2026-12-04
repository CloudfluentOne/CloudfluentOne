using CloudflareOne_Fluent.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using CloudflareOne_Fluent.Controls;

namespace CloudflareOne_Fluent.Views;

public sealed partial class NetworkPage : Page
{
    public MainPageViewModel ViewModel => App.ViewModel;
    public NetworkPage() { InitializeComponent(); NavigationCacheMode = NavigationCacheMode.Enabled; }
    protected override void OnNavigatedTo(NavigationEventArgs args)
    {
        base.OnNavigatedTo(args);
        _ = ViewModel.RefreshCommand.ExecuteAsync(null);
    }
    private void ConnectionSettings_Click(object sender, RoutedEventArgs args) => ((MainWindow)App.Window).OpenConnectionSettings();

    private async void ResetKeys_Click(object sender, RoutedEventArgs args) =>
        await MainPage.ConfirmRotateKeysAsync(XamlRoot, ActualTheme);

    private async void VirtualNetwork_Click(object sender, RoutedEventArgs args) => await NetworkActions.ChooseVirtualNetworkAsync(this, ViewModel);

    private async void Targets_Click(object sender, RoutedEventArgs args)
    {
        await ViewModel.ReadFeatureAsync("targets");
        if (ViewModel.ErrorVisible) return;
        await new ContentDialog { XamlRoot = XamlRoot, RequestedTheme = ActualTheme, Title = "Accessible targets", CloseButtonText = "Close",
            Content = new ScrollViewer { MaxHeight = 420, Content = new TextBlock { Text = ViewModel.FeatureResults, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true } } }.ShowAsync();
    }
}
