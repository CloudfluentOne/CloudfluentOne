using CloudflareOne.Core;
using CloudflareOne_Fluent.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;

namespace CloudflareOne_Fluent.Views;

public sealed partial class SplitTunnelPage : Page
{
    public MainPageViewModel ViewModel => App.ViewModel;

    public SplitTunnelPage()
    {
        InitializeComponent();
        NavigationCacheMode = NavigationCacheMode.Enabled;
    }

    private async void AddEntry_Click(object sender, RoutedEventArgs args) => await ShowDestinationDialogAsync();

    private async void EditRoute_Click(object sender, RoutedEventArgs args)
    {
        if (sender is FrameworkElement { Tag: RouteEntry route }) await ShowDestinationDialogAsync(route);
    }

    private void RouteMore_Click(object sender, RoutedEventArgs args)
    {
        if (sender is Button button && button.Parent is Grid { ContextFlyout: { } menu, DataContext: RouteEntry route })
        {
            ViewModel.SelectedRoute = route;
            menu.ShowAt(button);
        }
    }

    private void RouteRow_RightTapped(object sender, RightTappedRoutedEventArgs args)
    {
        if (sender is FrameworkElement { DataContext: RouteEntry route }) ViewModel.SelectedRoute = route;
    }

    private async Task ShowDestinationDialogAsync(RouteEntry? original = null)
    {
        var input = new TextBox { Header = "Domain or IP range", PlaceholderText = "example.com or 192.0.2.0/24", Text = original?.Value ?? ViewModel.NewRoute };
        AutomationProperties.SetName(input, "Domain or IP range");
        AutomationProperties.SetAutomationId(input, "RouteInput");
        var validation = new InfoBar { Severity = InfoBarSeverity.Error, IsClosable = false, IsOpen = false };
        AutomationProperties.SetAutomationId(validation, "AddEntryError");
        var content = new StackPanel { Spacing = 16 };
        var kind = new ComboBox { Header = "Destination type", ItemsSource = ViewModel.RouteKinds, SelectedItem = original?.Kind ?? ViewModel.RouteKind, HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(kind, "Destination type");
        AutomationProperties.SetAutomationId(kind, "RouteKind");
        content.Children.Add(kind);
        content.Children.Add(input);
        content.Children.Add(validation);
        bool CanSave() => MainPage.CanAdd(ViewModel.CanConfigure, input.Text)
            && (original is null || original.Value != input.Text.Trim() || original.Kind != kind.SelectedItem as string);
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = original is null ? "Add destination" : "Edit destination",
            Content = content,
            PrimaryButtonText = original is null ? "Add" : "Save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = CanSave()
        };
        input.TextChanged += (_, _) =>
        {
            if (original is null) ViewModel.NewRoute = input.Text;
            validation.IsOpen = false;
            dialog.IsPrimaryButtonEnabled = CanSave();
        };
        kind.SelectionChanged += (_, _) => dialog.IsPrimaryButtonEnabled = CanSave();
        dialog.PrimaryButtonClick += async (_, buttonArgs) =>
        {
            var deferral = buttonArgs.GetDeferral();
            buttonArgs.Cancel = true;
            input.IsEnabled = false;
            kind.IsEnabled = false;
            dialog.IsPrimaryButtonEnabled = false;
            ViewModel.RouteKind = kind.SelectedItem as string ?? ViewModel.RouteKind;
            try
            {
                if (original is null)
                {
                    await ViewModel.AddRouteCommand.ExecuteAsync(null);
                    buttonArgs.Cancel = ViewModel.ErrorVisible || !string.IsNullOrWhiteSpace(ViewModel.NewRoute);
                }
                else
                {
                    await ViewModel.EditRouteCommand.ExecuteAsync(new RouteEdit(original, ViewModel.RouteKind, input.Text));
                    buttonArgs.Cancel = !ViewModel.RouteEditSucceeded;
                }
                if (buttonArgs.Cancel)
                {
                    validation.Message = ViewModel.ErrorVisible ? ViewModel.ErrorMessage : "WARP is busy. Try again.";
                    validation.IsOpen = true;
                }
            }
            finally
            {
                input.IsEnabled = true;
                kind.IsEnabled = true;
                dialog.IsPrimaryButtonEnabled = CanSave();
                deferral.Complete();
            }
        };
        await dialog.ShowAsync();
    }

    private async void RemoveRoute_Click(object sender, RoutedEventArgs args)
    {
        if (sender is FrameworkElement { Tag: RouteEntry item } &&
            await MainPage.ConfirmAsync(XamlRoot, ActualTheme, "Remove destination?", item.Value, "Remove"))
        {
            ViewModel.SelectedRoute = item;
            await ViewModel.RemoveRouteCommand.ExecuteAsync(null);
        }
    }

    private async void ResetRoutes_Click(object sender, RoutedEventArgs args)
    {
        if (await MainPage.ConfirmAsync(XamlRoot, ActualTheme, "Restore default split tunnel entries?",
            "Custom split tunnel domains and IP ranges will be replaced by WARP defaults.", "Restore defaults"))
        {
            await ViewModel.ResetRoutesCommand.ExecuteAsync(null);
        }
    }
}
