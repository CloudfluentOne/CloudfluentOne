using CloudflareOne.Core;
using CloudflareOne_Fluent.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Navigation;
using CloudflareOne_Fluent.Controls;

namespace CloudflareOne_Fluent.Views;

public sealed partial class FallbackDomainsPage : Page
{
    public MainPageViewModel ViewModel => App.ViewModel;

    public FallbackDomainsPage()
    {
        InitializeComponent();
        NavigationCacheMode = NavigationCacheMode.Enabled;
    }

    private async void AddEntry_Click(object sender, RoutedEventArgs args)
    {
        var input = new TextBox { Header = "Domain suffix", PlaceholderText = "corp or home.arpa", Text = ViewModel.NewFallbackDomain };
        AutomationProperties.SetName(input, "Domain suffix");
        AutomationProperties.SetAutomationId(input, "FallbackInput");
        var validation = new InfoBar { Severity = InfoBarSeverity.Error, IsClosable = false, IsOpen = false };
        AutomationProperties.SetAutomationId(validation, "AddEntryError");
        var content = new StackPanel { Spacing = 16 };
        content.Children.Add(input);
        content.Children.Add(validation);
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = "Add fallback domain",
            Content = content,
            PrimaryButtonText = "Add",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = MainPage.CanAdd(ViewModel.CanConfigure, input.Text)
        };
        input.TextChanged += (_, _) =>
        {
            ViewModel.NewFallbackDomain = input.Text;
            validation.IsOpen = false;
            dialog.IsPrimaryButtonEnabled = MainPage.CanAdd(ViewModel.CanConfigure, input.Text);
        };
        dialog.PrimaryButtonClick += async (_, buttonArgs) =>
        {
            var deferral = buttonArgs.GetDeferral();
            buttonArgs.Cancel = true;
            input.IsEnabled = false;
            dialog.IsPrimaryButtonEnabled = false;
            try
            {
                await ViewModel.AddFallbackDomainCommand.ExecuteAsync(null);
                buttonArgs.Cancel = ViewModel.ErrorVisible || !string.IsNullOrWhiteSpace(ViewModel.NewFallbackDomain);
                if (buttonArgs.Cancel)
                {
                    validation.Message = ViewModel.ErrorVisible ? ViewModel.ErrorMessage : "WARP is busy. Try again.";
                    validation.IsOpen = true;
                }
            }
            finally
            {
                input.IsEnabled = true;
                dialog.IsPrimaryButtonEnabled = MainPage.CanAdd(ViewModel.CanConfigure, input.Text);
                deferral.Complete();
            }
        };
        await dialog.ShowAsync();
    }

    private async void RemoveFallback_Click(object sender, RoutedEventArgs args)
    {
        if (sender is FrameworkElement { Tag: FallbackDomainEntry item } &&
            await MainPage.ConfirmAsync(XamlRoot, ActualTheme, "Remove fallback domain?", item.Domain, "Remove"))
        {
            ViewModel.SelectedFallbackDomain = item;
            await ViewModel.RemoveFallbackDomainCommand.ExecuteAsync(null);
        }
    }

    private void FallbackMore_Click(object sender, RoutedEventArgs args)
    {
        if (sender is Button button && button.Parent is Grid { ContextFlyout: { } menu }) menu.ShowAt(button);
    }
    private async void EditFallback_Click(object sender, RoutedEventArgs args)
    {
        if (sender is FrameworkElement { Tag: FallbackDomainEntry item })
            await ActionDialogs.InputAsync(this, "Edit fallback domain", "Domain suffix", "Save", value => ViewModel.EditFallbackAsync(item.Domain, value), item.Domain);
    }

    private async void ResetFallback_Click(object sender, RoutedEventArgs args)
    {
        if (await MainPage.ConfirmAsync(XamlRoot, ActualTheme, "Restore default fallback domains?",
            "Custom local fallback domains will be replaced by WARP defaults.", "Restore defaults"))
        {
            await ViewModel.ResetFallbackDomainsCommand.ExecuteAsync(null);
        }
    }
}
