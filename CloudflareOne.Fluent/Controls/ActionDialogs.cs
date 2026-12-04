using CloudflareOne_Fluent.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace CloudflareOne_Fluent.Controls;

public static class ActionDialogs
{
    public static async Task InputAsync(FrameworkElement owner, string title, string label, string primary,
        Func<string, Task<bool>> save, string initial = "", bool secret = false, string description = "")
    {
        var input = new TextBox { Header = label, Text = initial, MinWidth = 280 };
        var password = new PasswordBox { Header = label, MinWidth = 280 };
        AutomationProperties.SetAutomationId(input, "ActionInput");
        AutomationProperties.SetAutomationId(password, "ActionSecret");
        var error = new InfoBar { Severity = InfoBarSeverity.Error, IsClosable = false };
        AutomationProperties.SetAutomationId(error, "ActionError");
        var content = new StackPanel { Spacing = 16 };
        if (description.Length > 0) content.Children.Add(new TextBlock { Text = description, TextWrapping = TextWrapping.Wrap });
        content.Children.Add(secret ? password : input);
        content.Children.Add(error);
        var dialog = new ContentDialog { XamlRoot = owner.XamlRoot, RequestedTheme = owner.ActualTheme,
            Title = title, Content = content, PrimaryButtonText = primary, CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Close };
        dialog.PrimaryButtonClick += async (_, e) =>
        {
            var deferral = e.GetDeferral(); e.Cancel = true;
            input.IsEnabled = password.IsEnabled = dialog.IsPrimaryButtonEnabled = false;
            try { e.Cancel = !await save(secret ? password.Password : input.Text); }
            catch (Exception exception) { error.Message = exception.Message; error.IsOpen = true; }
            finally
            {
                if (e.Cancel && !error.IsOpen) { error.Message = App.ViewModel.ErrorMessage; error.IsOpen = true; }
                input.IsEnabled = password.IsEnabled = dialog.IsPrimaryButtonEnabled = true;
                deferral.Complete();
            }
        };
        await dialog.ShowAsync();
        password.Password = "";
    }

    public static async Task ChoiceAsync(FrameworkElement owner, string title, string label, IReadOnlyList<string> choices, Func<int, Task<bool>> save)
    {
        var choice = new ComboBox { Header = label, ItemsSource = choices.ToArray(), HorizontalAlignment = HorizontalAlignment.Stretch, MinWidth = 280 };
        AutomationProperties.SetAutomationId(choice, "ActionChoice");
        var error = new InfoBar { Severity = InfoBarSeverity.Error, IsClosable = false };
        var content = new StackPanel { Spacing = 16 }; content.Children.Add(choice); content.Children.Add(error);
        var dialog = new ContentDialog { XamlRoot = owner.XamlRoot, RequestedTheme = owner.ActualTheme, Title = title, Content = content,
            PrimaryButtonText = "Apply", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Close, IsPrimaryButtonEnabled = false };
        choice.SelectionChanged += (_, _) => dialog.IsPrimaryButtonEnabled = choice.SelectedIndex >= 0;
        dialog.PrimaryButtonClick += async (_, e) =>
        {
            var deferral = e.GetDeferral(); e.Cancel = true; choice.IsEnabled = dialog.IsPrimaryButtonEnabled = false;
            try { e.Cancel = !await save(choice.SelectedIndex); }
            catch (Exception exception) { error.Message = exception.Message; error.IsOpen = true; }
            finally { if (e.Cancel && !error.IsOpen) { error.Message = App.ViewModel.ErrorMessage; error.IsOpen = true; } choice.IsEnabled = dialog.IsPrimaryButtonEnabled = true; deferral.Complete(); }
        };
        await dialog.ShowAsync();
    }
}
