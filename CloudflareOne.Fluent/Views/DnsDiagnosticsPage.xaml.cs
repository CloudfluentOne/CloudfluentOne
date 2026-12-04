using System.ComponentModel;
using CloudflareOne_Fluent.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace CloudflareOne_Fluent.Views;

public sealed partial class DnsDiagnosticsPage : Page
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    public MainPageViewModel ViewModel => App.ViewModel;
    public DnsDiagnosticsPage()
    {
        InitializeComponent();
        _timer.Tick += async (_, _) => await ViewModel.SampleDnsLogAsync();
        Loaded += (_, _) => { DnsStatsExpander.IsExpanded = true; ViewModel.PropertyChanged += ModelChanged; if (ViewModel.DnsLogging) _timer.Start(); };
        Unloaded += async (_, _) => { _timer.Stop(); ViewModel.PropertyChanged -= ModelChanged; await ViewModel.StopDnsLoggingAsync(); };
    }
    private void ModelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(MainPageViewModel.DnsLogging))
        {
            if (ViewModel.DnsLogging && ViewModel.IsMainWindowVisible) _timer.Start();
            else { _timer.Stop(); if (ViewModel.DnsLogging) _ = ViewModel.StopDnsLoggingAsync(); }
        }
    }
    private async void Refresh_Click(object sender, RoutedEventArgs args) => await ViewModel.RefreshDnsStatsAsync();
    private async void Start_Click(object sender, RoutedEventArgs args) => await ViewModel.StartDnsLoggingAsync();
    private async void Stop_Click(object sender, RoutedEventArgs args) => await ViewModel.StopDnsLoggingAsync();
    private void Clear_Click(object sender, RoutedEventArgs args) => ViewModel.DnsQueries.Clear();
}
