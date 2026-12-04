using CloudflareOne_Fluent.ViewModels;
using CloudflareOne_Fluent.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.UI.Xaml.Input;

namespace CloudflareOne_Fluent.Views;

public sealed partial class TrustedNetworksPage : Page
{
    public MainPageViewModel ViewModel => App.ViewModel;

    public TrustedNetworksPage()
    {
        InitializeComponent();
        NavigationCacheMode = NavigationCacheMode.Enabled;
    }

    private async void AddEntry_Click(object sender, RoutedEventArgs args)
    {
        var input = new TextBox { Header = "Wi-Fi network name (SSID)", PlaceholderText = "Network name", Text = ViewModel.NewSsid };
        AutomationProperties.SetName(input, "Wi-Fi network name (SSID)");
        AutomationProperties.SetAutomationId(input, "TrustedSsid");
        var validation = new InfoBar { Severity = InfoBarSeverity.Error, IsClosable = false, IsOpen = false };
        AutomationProperties.SetAutomationId(validation, "AddEntryError");
        var content = new StackPanel { Spacing = 16 };
        content.Children.Add(input);
        Button? currentNetwork = null;
        if (!string.IsNullOrWhiteSpace(ViewModel.CurrentWifiSsid))
        {
            currentNetwork = new Button { Content = "Use current Wi-Fi" };
            AutomationProperties.SetAutomationId(currentNetwork, "UseCurrentWifi");
            AutomationProperties.SetName(currentNetwork, "Use current Wi-Fi network");
            currentNetwork.Click += (_, _) => input.Text = ViewModel.CurrentWifiSsid;
            content.Children.Add(currentNetwork);
        }
        content.Children.Add(validation);
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = "Add Wi-Fi network",
            Content = content,
            PrimaryButtonText = "Add",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = MainPage.CanAdd(ViewModel.CanConfigure, input.Text)
        };
        input.TextChanged += (_, _) =>
        {
            ViewModel.NewSsid = input.Text;
            validation.IsOpen = false;
            dialog.IsPrimaryButtonEnabled = MainPage.CanAdd(ViewModel.CanConfigure, input.Text);
        };
        dialog.PrimaryButtonClick += async (_, buttonArgs) =>
        {
            var deferral = buttonArgs.GetDeferral();
            buttonArgs.Cancel = true;
            input.IsEnabled = false;
            if (currentNetwork is not null) currentNetwork.IsEnabled = false;
            dialog.IsPrimaryButtonEnabled = false;
            try
            {
                await ViewModel.AddSsidCommand.ExecuteAsync(null);
                buttonArgs.Cancel = ViewModel.ErrorVisible || !string.IsNullOrWhiteSpace(ViewModel.NewSsid);
                if (buttonArgs.Cancel)
                {
                    validation.Message = ViewModel.ErrorVisible ? ViewModel.ErrorMessage : "WARP is busy. Try again.";
                    validation.IsOpen = true;
                }
            }
            finally
            {
                input.IsEnabled = true;
                if (currentNetwork is not null) currentNetwork.IsEnabled = true;
                dialog.IsPrimaryButtonEnabled = MainPage.CanAdd(ViewModel.CanConfigure, input.Text);
                deferral.Complete();
            }
        };
        await dialog.ShowAsync();
    }

    private async void RemoveSsid_Click(object sender, RoutedEventArgs args)
    {
        if (sender is FrameworkElement { Tag: string item } &&
            await MainPage.ConfirmAsync(XamlRoot, ActualTheme, "Remove trusted network?", item, "Remove"))
        {
            ViewModel.SelectedSsid = item;
            await ViewModel.RemoveSsidCommand.ExecuteAsync(null);
        }
    }

    private void SsidMore_Click(object sender, RoutedEventArgs args)
    {
        if (sender is Button button && button.Parent is Grid { ContextFlyout: { } menu, DataContext: string ssid })
        {
            ViewModel.SelectedSsid = ssid;
            menu.ShowAt(button);
        }
    }

    private void SsidRow_RightTapped(object sender, RightTappedRoutedEventArgs args)
    {
        if (sender is FrameworkElement { DataContext: string ssid }) ViewModel.SelectedSsid = ssid;
    }

    private async void EditSsid_Click(object sender, RoutedEventArgs args)
    {
        if (sender is FrameworkElement { Tag: string ssid })
            await ActionDialogs.InputAsync(this, "Edit Wi-Fi network", "Wi-Fi network name (SSID)", "Save",
                value => ViewModel.EditSsidAsync(ssid, value), ssid);
    }

}
