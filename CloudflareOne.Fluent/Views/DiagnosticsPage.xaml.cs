using CloudflareOne_Fluent.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.Windows.Storage.Pickers;
using Windows.ApplicationModel.DataTransfer;
using Microsoft.UI.Xaml.Automation;
using System.ComponentModel;
using CommunityToolkit.WinUI.Controls;

namespace CloudflareOne_Fluent.Views;

public sealed partial class DiagnosticsPage : Page
{
    private bool _samplingAttached;
    public MainPageViewModel ViewModel => App.ViewModel;

    public DiagnosticsPage()
    {
        InitializeComponent();
        NavigationCacheMode = NavigationCacheMode.Enabled;
        Loaded += (_, _) => SetSamplingActive(true);
        Unloaded += (_, _) => SetSamplingActive(false);
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ConnectionPathExpander.IsExpanded = true;
        BusiestAppsExpander.IsExpanded = true;
        NetworkDetailsExpander.IsExpanded = true;
        WarpServiceExpander.IsExpanded = true;
        SetSamplingActive(true);
        _ = ViewModel.RefreshCommand.ExecuteAsync(null);
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        SetSamplingActive(false);
    }

    private void SetSamplingActive(bool active)
    {
        if (_samplingAttached == active) return;
        _samplingAttached = active;
        ViewModel.IsDiagnosticsActive = active;
        if (active) ViewModel.DiagnosticsSampled += Diagnostics_Sampled;
        else ViewModel.DiagnosticsSampled -= Diagnostics_Sampled;
    }

    private async void TroubleshootingTools_Click(object sender, RoutedEventArgs args)
    {
        var selected = "";
        var content = new StackPanel { Spacing = 4 };
        var dialog = new ContentDialog { XamlRoot = XamlRoot, RequestedTheme = ActualTheme, Title = "Troubleshooting tools", Content = content, CloseButtonText = "Close" };
        dialog.Resources["ContentDialogMaxWidth"] = 640d;
        void AddSection(string title, string description, IconElement icon, params (string Text, string Action, string Id)[] actions)
        {
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            foreach (var action in actions)
            {
                var button = new Button { Content = action.Text, IsEnabled = !ViewModel.DiagnosticToolRunning };
                AutomationProperties.SetAutomationId(button, action.Id);
                button.Click += (_, _) => { selected = action.Action; dialog.Hide(); };
                buttons.Children.Add(button);
            }
            content.Children.Add(new SettingsCard { Header = title, Description = description, HeaderIcon = icon, Content = buttons });
        }
        AddSection("Summary report", "Current status and device metrics", new SymbolIcon(Symbol.Copy), ("Copy", "copy", "CopyDiagnostics"), ("Save", "save", "SaveDiagnosticReport"));
        AddSection("Full diagnostics", "Collect logs and settings as a ZIP", new SymbolIcon(Symbol.Save), ("Collect", "bundle", "CollectDiagnostics"));
        AddSection("Wi-Fi login test", "Reconnect Wi-Fi and record sign-in issues", new FontIcon { Glyph = "\uE701" }, ("Start", "portal", "PortalTest"));
        await dialog.ShowAsync();
        switch (selected)
        {
            case "copy": ViewModel.CopyDiagnosticsCommand.Execute(null); break;
            case "save": await SaveReportAsync(); break;
            case "bundle": await CollectAsync(false); break;
            case "portal": await CollectAsync(true); break;
        }
    }

    private void Diagnostics_Sampled(object? sender, EventArgs e)
    {
        if (!ViewModel.IsMainWindowVisible) return;
        CpuTile.AddSample(ViewModel.CpuPercent, 100);
        MemoryTile.AddSample(ViewModel.MemoryPercent, 100);
        LatencyTile.AddSample(ViewModel.TunnelLatencyMs);
        LossTile.AddSample(ViewModel.TunnelLossPercent, 100);
        TrafficInTile.AddSample(ViewModel.TunnelInMbps);
        TrafficOutTile.AddSample(ViewModel.TunnelOutMbps);
    }

    private async Task SaveReportAsync()
    {
        var include = new CheckBox { Content = "Include network names, addresses, and endpoint details" };
        if (!await MainPage.ConfirmAsync(XamlRoot, ActualTheme, "Save diagnostic summary", include, "Choose file")) return;
        try
        {
            var picker = new FileSavePicker(App.Window.AppWindow.Id) { SuggestedFileName = $"CloudfluentOne-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}", DefaultFileExtension = ".txt" };
            picker.FileTypeChoices.Add("Text document", new List<string> { ".txt" });
            var result = await picker.PickSaveFileAsync();
            if (result is null) return;
            await File.WriteAllTextAsync(result.Path, ViewModel.BuildDiagnosticReport(include.IsChecked == true));
            ViewModel.Notice = "Diagnostic summary saved.";
        }
        catch (Exception error) { ViewModel.ErrorMessage = error.Message; ViewModel.ErrorVisible = true; }
    }
    private async Task CollectAsync(bool portal)
    {
        if (!await MainPage.ConfirmAsync(XamlRoot, ActualTheme, portal ? "Run Wi-Fi login test?" : "Collect full diagnostics?",
            portal ? "This briefly disconnects Wi-Fi and may interrupt calls, downloads, and this session. The saved ZIP includes diagnostic logs and network identifiers. Review it before sharing."
                : "The ZIP contains logs, settings, and network identifiers. Review it before sharing. Nothing is uploaded by this action.", "Choose folder")) return;
        try
        {
            var picker = new FolderPicker(App.Window.AppWindow.Id);
            var result = await picker.PickSingleFolderAsync();
            if (result is not null) await RunWithProgressAsync(portal ? "portal" : "bundle", result.Path);
        }
        catch (Exception error) { ViewModel.ErrorMessage = error.Message; ViewModel.ErrorVisible = true; }
    }
    private async void SpeedTest_Click(object sender, RoutedEventArgs e)
    {
        if (await MainPage.ConfirmAsync(XamlRoot, ActualTheme, "Run speed comparison?", "This transfers test traffic over your default network and the WARP tunnel. It can use significant data and temporarily affect other applications.", "Run test"))
            await RunWithProgressAsync("speed");
    }
    private void DnsDiagnostics_Click(object sender, RoutedEventArgs args) => ((MainWindow)App.Window).OpenSettingsSubPage(typeof(DnsDiagnosticsPage));

    private async void RestartService_Click(object sender, RoutedEventArgs args)
    {
        if (await MainPage.ConfirmAsync(XamlRoot, ActualTheme, "Restart WARP service?",
            "This interrupts WARP connections and asks Windows for administrator permission. A restart can recover a stuck service but does not fix service memory leaks.", "Restart"))
            await ViewModel.RestartWarpServiceAsync();
    }
    private async Task RunWithProgressAsync(string kind, string? folder = null)
    {
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var result = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        var progress = new ProgressBar { IsIndeterminate = true };
        var content = new StackPanel { Spacing = 16, MinWidth = 320 };
        content.Children.Add(status); content.Children.Add(progress); content.Children.Add(new ScrollViewer { Content = result, MaxHeight = 280 });
        var dialog = new ContentDialog { XamlRoot = XamlRoot, RequestedTheme = ActualTheme, Title = kind == "speed" ? "Speed test" : "Collecting diagnostics", Content = content, CloseButtonText = "Stop" };
        void Update(object? sender, PropertyChangedEventArgs e)
        {
            status.Text = ViewModel.DiagnosticToolStatus; result.Text = ViewModel.DiagnosticToolResult;
            progress.Visibility = ViewModel.DiagnosticToolRunning ? Visibility.Visible : Visibility.Collapsed;
        }
        ViewModel.PropertyChanged += Update;
        dialog.Closing += (_, _) => { if (ViewModel.DiagnosticToolRunning) ViewModel.CancelDiagnosticTool(); };
        try
        {
            var showing = dialog.ShowAsync();
            await ViewModel.RunDiagnosticToolAsync(kind, folder);
            dialog.CloseButtonText = "Close";
            await showing;
        }
        finally { ViewModel.PropertyChanged -= Update; }
    }
}
