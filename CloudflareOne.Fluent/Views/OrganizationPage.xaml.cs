using CloudflareOne_Fluent.Controls;
using CloudflareOne_Fluent.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace CloudflareOne_Fluent.Views;

public sealed partial class OrganizationPage : Page
{
    public MainPageViewModel ViewModel => App.ViewModel;
    public OrganizationPage() => InitializeComponent();
    private async void ReadFeature_Click(object sender, RoutedEventArgs e) { if (sender is Button { Tag: string feature }) await ViewModel.ReadFeatureAsync(feature); }
    private async void Override_Click(object sender, RoutedEventArgs e) => await ActionDialogs.InputAsync(this, "Administrator override", "Seven-digit code", "Apply", ViewModel.UnlockAsync, secret: true);
    private async void UninstallCode_Click(object sender, RoutedEventArgs e) => await ActionDialogs.InputAsync(this, "Authorize protected operation", "Device uninstall code", "Authorize", ViewModel.AuthorizeUninstallAsync, secret: true);
    private async void LocalNetwork_Click(object sender, RoutedEventArgs e) => await ActionDialogs.ChoiceAsync(this, "Local network resources", "Access", ["Temporarily allow access", "End temporary access"], i => ViewModel.SetLocalAccessAsync(i == 0));
    private async void Acceleration_Click(object sender, RoutedEventArgs e) => await ActionDialogs.ChoiceAsync(this, "Endpoint selection", "Connection endpoints", ["Automatic", "Nearest Cloudflare ingress", "Global Acceleration"], i => ViewModel.SetAccelerationAsync(new[] { "clear", "anycast", "global-acceleration" }[i]));
    private async void VirtualNetwork_Click(object sender, RoutedEventArgs e)
    {
        await NetworkActions.ChooseVirtualNetworkAsync(this, ViewModel);
    }
    private async void Endpoint_Click(object sender, RoutedEventArgs e)
    {
        var kind = new ComboBox { Header = "Endpoint type", ItemsSource = new[] { "Tunnel", "API" }, SelectedIndex = 0 };
        var input = new TextBox { Header = "IP address (tunnel: include port)", PlaceholderText = "Leave empty to restore automatic selection" };
        var content = new StackPanel { Spacing = 12 }; content.Children.Add(kind); content.Children.Add(input);
        if (await MainPage.ConfirmAsync(XamlRoot, ActualTheme, "Custom endpoint", content, "Apply"))
            await ViewModel.SetEndpointAsync(kind.SelectedIndex == 0 ? "tunnel" : "api", input.Text);
    }
    private async void Support_Click(object sender, RoutedEventArgs e)
    {
        var uri = await ViewModel.ReadSupportUriAsync();
        if (uri is not null) await Windows.System.Launcher.LaunchUriAsync(uri);
    }
}
