using System.ComponentModel;
using System.Runtime.InteropServices;
using CloudflareOne_Fluent.ViewModels;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace CloudflareOne_Fluent;

public sealed partial class TrayFlyoutWindow : Window
{
    private readonly MainWindow _owner;
    private bool _hasActivated;
    private bool _closing;
    private bool _settingsPointerOver;
    private bool _revealPending;
    private int _showVersion;
    private Windows.Graphics.RectInt32 _iconBounds;
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetForegroundWindow(nint window);
    public MainPageViewModel ViewModel => App.ViewModel;
    public bool IsOpen { get; private set; }
    public CornerRadius FooterCorners(CornerRadius radius) => new(0, 0, radius.BottomRight, radius.BottomLeft);

    public TrayFlyoutWindow(MainWindow owner)
    {
        _owner = owner;
        InitializeComponent();
        AppWindow.IsShownInSwitchers = false;
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = true;
        }
        TrayFlyoutPlacement.ConfigureFrame(WinRT.Interop.WindowNative.GetWindowHandle(this));
        Activated += (_, args) =>
        {
            if (args.WindowActivationState == WindowActivationState.Deactivated)
            {
                if (IsOpen && _hasActivated && !_revealPending)
                {
                    Hide();
                }
            }
            else _hasActivated = true;
        };
        AppWindow.Closing += (_, args) =>
        {
            if (_closing) return;
            args.Cancel = true;
            Hide();
        };
        Closed += (_, _) => ViewModel.PropertyChanged -= ViewModel_PropertyChanged;
        ViewModel.PropertyChanged += ViewModel_PropertyChanged;
        ApplyTheme();
    }

    public void Toggle(Windows.Graphics.RectInt32 iconBounds)
    {
        if (IsOpen) { Hide(); return; }
        _hasActivated = false;
        ApplyTheme();
        _iconBounds = iconBounds;
        UpdateSize();
        IsOpen = true;
        _owner.UpdatePollingInterval();
        CloudVisual.Visibility = ViewModel.HasConnectionFailure ? Visibility.Collapsed : Visibility.Visible;
        _showVersion++;
        _revealPending = true;
        // Prepare the XAML frame without exposing the empty native backdrop.
        TrayFlyoutPlacement.SetCloaked(WinRT.Interop.WindowNative.GetWindowHandle(this), true);
        CompositionTarget.Rendered += FirstFrameRendered;
        AppWindow.Show(false);
        if (!Root.IsLoaded) Activate();
        Root.UpdateLayout();
    }

    private async void FirstFrameRendered(object? sender, RenderedEventArgs args)
    {
        if (!_revealPending || !IsOpen || !Root.IsLoaded || Root.ActualWidth <= 0) return;
        CompositionTarget.Rendered -= FirstFrameRendered;
        var version = _showVersion;
        await ElementCompositionPreview.GetElementVisual(Root).Compositor.RequestCommitAsync();
        if (!IsOpen || _closing || version != _showVersion) return;
        _revealPending = false;
        TrayFlyoutPlacement.SetCloaked(WinRT.Interop.WindowNative.GetWindowHandle(this), false);
        Activate();
        SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(this));
        ConnectButton.Focus(FocusState.Programmatic);
        _ = ViewModel.PollAsync(isForeground: true);
    }

    public void Dismiss()
    {
        Hide();
    }

    private void Hide()
    {
        IsOpen = false;
        _owner.UpdatePollingInterval();
        _showVersion++;
        _revealPending = false;
        CompositionTarget.Rendered -= FirstFrameRendered;
        _settingsPointerOver = false;
        AnimatedIcon.SetState(SettingsIcon, "Normal");
        ModeSelector.IsDropDownOpen = false;
        CloudVisual.Visibility = Visibility.Collapsed;
        AppWindow.Hide();
    }

    public void CloseForExit()
    {
        _closing = true;
        _showVersion++;
        CompositionTarget.Rendered -= FirstFrameRendered;
        Close();
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (IsOpen && args.PropertyName is nameof(MainPageViewModel.IsPaused) or nameof(MainPageViewModel.HasCaptivePortal)) UpdateSize();
        if (args.PropertyName == nameof(MainPageViewModel.ThemeIndex)) ApplyTheme();
        if (args.PropertyName == nameof(MainPageViewModel.HasConnectionFailure) && IsOpen)
            CloudVisual.Visibility = ViewModel.HasConnectionFailure ? Visibility.Collapsed : Visibility.Visible;
    }

    private void UpdateSize() => TrayFlyoutPlacement.Position(AppWindow, _iconBounds, 360,
        448 + (ViewModel.IsPaused ? 48 : 0) + (ViewModel.HasCaptivePortal ? 48 : 0));

    private void ApplyTheme() => Root.RequestedTheme = ViewModel.ThemeIndex switch
    {
        1 => ElementTheme.Light, 2 => ElementTheme.Dark, _ => ElementTheme.Default
    };

    private async void ModeSelector_SelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (!IsOpen || !ViewModel.CanChangeMode || ModeSelector.SelectedItem is not ModeOption mode || mode == ViewModel.SelectedMode) return;
        ViewModel.SelectedMode = mode;
        await ViewModel.ApplyModeCommand.ExecuteAsync(null);
    }

    private void OpenApp_Click(object sender, RoutedEventArgs args) => _owner.ShowWindow();
    private void Settings_Click(object sender, RoutedEventArgs args)
    {
        _owner.ShowWindow();
        _owner.NavigatePrimary("settings");
    }

    private void Settings_PointerEntered(object sender, PointerRoutedEventArgs args)
    {
        _settingsPointerOver = true;
        UpdateSettingsIcon();
    }

    private void Settings_PointerExited(object sender, PointerRoutedEventArgs args)
    {
        _settingsPointerOver = false;
        UpdateSettingsIcon();
    }

    private void Settings_GotFocus(object sender, RoutedEventArgs args) => UpdateSettingsIcon();
    private void Settings_LostFocus(object sender, RoutedEventArgs args) => UpdateSettingsIcon();
    private void UpdateSettingsIcon() => AnimatedIcon.SetState(SettingsIcon,
        _settingsPointerOver || SettingsButton.FocusState == FocusState.Keyboard ? "PointerOver" : "Normal");

    private void Root_KeyDown(object sender, KeyRoutedEventArgs args)
    {
        if (args.Key != VirtualKey.Escape) return;
        Dismiss();
        args.Handled = true;
    }
}
