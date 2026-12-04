using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace CloudflareOne_Fluent.Controls;

public sealed partial class StatusBadge : UserControl
{
    public static readonly DependencyProperty StatusProperty =
        DependencyProperty.Register(nameof(Status), typeof(string), typeof(StatusBadge), new PropertyMetadata(""));

    public static readonly DependencyProperty IsConnectedProperty =
        DependencyProperty.Register(nameof(IsConnected), typeof(bool), typeof(StatusBadge), new PropertyMetadata(false));

    public static readonly DependencyProperty IsTransitioningProperty =
        DependencyProperty.Register(nameof(IsTransitioning), typeof(bool), typeof(StatusBadge), new PropertyMetadata(false));

    public string Status
    {
        get => (string)GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    public bool IsConnected
    {
        get => (bool)GetValue(IsConnectedProperty);
        set => SetValue(IsConnectedProperty, value);
    }

    public bool IsTransitioning
    {
        get => (bool)GetValue(IsTransitioningProperty);
        set => SetValue(IsTransitioningProperty, value);
    }

    public StatusBadge() => InitializeComponent();
}
