using CloudflareOne_Fluent.ViewModels;
using CloudflareOne_Fluent.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace CloudflareOne_Fluent;

public partial class App : Application
{
    public static Window Window { get; private set; } = null!;
    public static MainPageViewModel ViewModel { get; private set; } = null!;
    internal static AppNotifications Notifications { get; } = new();
    public App()
    {
        InitializeComponent();
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        var instance = AppInstance.FindOrRegisterForKey("CloudflareOneFluent");
        if (!instance.IsCurrent)
        {
            await instance.RedirectActivationToAsync(AppInstance.GetCurrent().GetActivatedEventArgs());
            Exit();
            return;
        }
        var dispatcher = DispatcherQueue.GetForCurrentThread();
        Notifications.Register(() => dispatcher.TryEnqueue(() => (Window as MainWindow)?.ShowWindow()));
        var activation = AppInstance.GetCurrent().GetActivatedEventArgs();
        ViewModel = new MainPageViewModel();
        var window = new MainWindow();
        Window = window;
        instance.Activated += (_, incoming) =>
        {
            if (!IsBackgroundActivation(incoming))
                Window.DispatcherQueue.TryEnqueue(window.ShowWindow);
        };
        var background = IsBackgroundActivation(activation) || Environment.GetCommandLineArgs().Skip(1).Contains("--tray");
        if (background && window.TryStartInTray())
            await window.InitializeAsync();
        else
            Window.Activate();
    }

    private static bool IsBackgroundActivation(AppActivationArguments activation) =>
        activation.Kind == ExtendedActivationKind.StartupTask
        || activation.Data is Windows.ApplicationModel.Activation.ILaunchActivatedEventArgs { Arguments: "--tray" };
}
