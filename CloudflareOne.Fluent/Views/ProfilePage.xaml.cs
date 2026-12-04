using CloudflareOne_Fluent.Controls;
using CloudflareOne_Fluent.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using System.ComponentModel;

namespace CloudflareOne_Fluent.Views;

public sealed partial class ProfilePage : Page
{
    private ContentDialog? _licenseDialog;
    protected override void OnNavigatedFrom(NavigationEventArgs args)
    {
        _licenseDialog?.Hide();
        base.OnNavigatedFrom(args);
    }
    public MainPageViewModel ViewModel => App.ViewModel;
    public ProfilePage() { InitializeComponent(); NavigationCacheMode = NavigationCacheMode.Enabled; }
    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        await ViewModel.RefreshCommand.ExecuteAsync(null);
        if (ViewModel.CanUsePersonalFeatures) await ViewModel.ReadAccountDevicesAsync(announce: false);
    }
    private Task ChangeLicenseAsync() => ActionDialogs.InputAsync(this, "Change license key", "License key", "Save", ViewModel.ChangeLicenseAsync, secret: true,
        description: "This attaches your device to the account associated with the key. Existing routing or entitlements may change.");

    private async void ViewLicense_Click(object sender, RoutedEventArgs args)
    {
        if (!ViewModel.HasLicense || _licenseDialog is not null) return;
        var key = new TextBlock { Text = ViewModel.CurrentLicense, IsTextSelectionEnabled = true, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetName(key, "Current license key");
        AutomationProperties.SetAutomationId(key, "LicenseKeyValue");
        var dialog = new ContentDialog { XamlRoot = XamlRoot, RequestedTheme = ActualTheme, Title = "License key", Content = key,
            PrimaryButtonText = "Copy key", SecondaryButtonText = "Change key", CloseButtonText = "Close",
            IsSecondaryButtonEnabled = ViewModel.CanUsePersonalFeatures, DefaultButton = ContentDialogButton.Close };
        _licenseDialog = dialog;
        void HideWhenWindowHidden(object? source, PropertyChangedEventArgs change)
        {
            if (change.PropertyName == nameof(MainPageViewModel.IsMainWindowVisible) && !ViewModel.IsMainWindowVisible) dialog.Hide();
        }
        ViewModel.PropertyChanged += HideWhenWindowHidden;
        ContentDialogResult result;
        try { result = await dialog.ShowAsync(); }
        finally { ViewModel.PropertyChanged -= HideWhenWindowHidden; key.Text = ""; _licenseDialog = null; }
        if (result == ContentDialogResult.Primary) ViewModel.CopyLicenseCommand.Execute(null);
        else if (result == ContentDialogResult.Secondary) await ChangeLicenseAsync();
    }
    private async void ReadDevices_Click(object sender, RoutedEventArgs e) => await ViewModel.ReadAccountDevicesAsync();
    private async void Reauthenticate_Click(object sender, RoutedEventArgs e) => await ViewModel.ReauthenticateAsync();
    private async void CompleteEnrollment_Click(object sender, RoutedEventArgs e) => await ActionDialogs.InputAsync(this, "Complete enrollment", "Cloudflare callback URL", "Complete", ViewModel.CompleteRegistrationAsync, secret: true,
        description: "Paste the com.cloudflare.warp URL from your enrollment success page. It contains a short-lived credential and is cleared when this dialog closes.");
    private void Organization_Click(object sender, RoutedEventArgs e) => ((MainWindow)App.Window).OpenSettingsSubPage(typeof(OrganizationPage));
    private async void RegisterPersonal_Click(object sender, RoutedEventArgs e) => await RegisterAsync(false);
    private async void JoinTeam_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.HasRegistration)
        {
            await MainPage.ConfirmAsync(XamlRoot, ActualTheme, "Remove the current registration first", "Joining a team replaces your current account. Use Remove registration when you are ready, then join the team.", "OK");
            return;
        }
        await RegisterAsync(true);
    }
    private async Task RegisterAsync(bool team)
    {
        var content = new StackPanel { Spacing = 12 };
        var name = new TextBox { Header = "Team name", PlaceholderText = "your-team" };
        AutomationProperties.SetAutomationId(name, "TeamName");
        if (team) content.Children.Add(name);
        content.Children.Add(new HyperlinkButton { Content = "Cloudflare terms of service", NavigateUri = new Uri("https://www.cloudflare.com/application/terms/") });
        content.Children.Add(new HyperlinkButton { Content = "Cloudflare privacy policy", NavigateUri = new Uri("https://www.cloudflare.com/application/privacypolicy/") });
        var accepted = new CheckBox { Content = "I accept Cloudflare's terms and privacy policy" };
        AutomationProperties.SetAutomationId(accepted, "AcceptCloudflareTerms");
        content.Children.Add(accepted);
        var error = new InfoBar { Severity = InfoBarSeverity.Error, IsClosable = false }; content.Children.Add(error);
        var dialog = new ContentDialog { XamlRoot = XamlRoot, RequestedTheme = ActualTheme, Title = team ? "Join Cloudflare One" : "Set up personal WARP",
            Content = content, PrimaryButtonText = team ? "Continue in browser" : "Create registration", CloseButtonText = "Cancel", IsPrimaryButtonEnabled = false, DefaultButton = ContentDialogButton.Close };
        accepted.Checked += (_, _) => dialog.IsPrimaryButtonEnabled = true;
        accepted.Unchecked += (_, _) => dialog.IsPrimaryButtonEnabled = false;
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral(); args.Cancel = true; dialog.IsPrimaryButtonEnabled = false;
            try { args.Cancel = !await ViewModel.RegisterAsync(team ? name.Text : null, accepted.IsChecked == true); if (args.Cancel) { error.Message = ViewModel.ErrorMessage; error.IsOpen = true; } }
            finally { dialog.IsPrimaryButtonEnabled = accepted.IsChecked == true; deferral.Complete(); }
        };
        await dialog.ShowAsync();
    }
    private async void RemoveRegistration_Click(object sender, RoutedEventArgs e)
    {
        if (await MainPage.ConfirmAsync(XamlRoot, ActualTheme, "Remove this registration?", "This may disconnect WARP and remove access to your account or organization. Cloudflare policy may prevent removal. Your license will not be stored by Cloudfluent One.", "Remove registration"))
            await ViewModel.DeleteRegistrationAsync();
    }
}
