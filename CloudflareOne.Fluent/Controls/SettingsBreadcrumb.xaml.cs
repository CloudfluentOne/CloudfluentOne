using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace CloudflareOne_Fluent.Controls;

public sealed partial class SettingsBreadcrumb : UserControl
{
    public static readonly DependencyProperty CurrentPageProperty =
        DependencyProperty.Register(nameof(CurrentPage), typeof(string), typeof(SettingsBreadcrumb),
            new PropertyMetadata("", OnCurrentPageChanged));
    public static readonly DependencyProperty ParentPageProperty =
        DependencyProperty.Register(nameof(ParentPage), typeof(string), typeof(SettingsBreadcrumb), new PropertyMetadata("Settings", OnCurrentPageChanged));
    public string ParentPage { get => (string)GetValue(ParentPageProperty); set => SetValue(ParentPageProperty, value); }

    public string CurrentPage
    {
        get => (string)GetValue(CurrentPageProperty);
        set => SetValue(CurrentPageProperty, value);
    }

    public SettingsBreadcrumb()
    {
        InitializeComponent();
        UpdateItems();
    }

    private static void OnCurrentPageChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((SettingsBreadcrumb)d).UpdateItems();

    private void UpdateItems() =>
        Breadcrumbs.ItemsSource = string.IsNullOrWhiteSpace(CurrentPage)
            ? new[] { ParentPage }
            : new[] { ParentPage, CurrentPage };

    private void Breadcrumbs_ItemClicked(BreadcrumbBar sender, BreadcrumbBarItemClickedEventArgs args)
    {
        if (args.Index == 0)
            (App.Window as MainWindow)?.GoBack();
    }
}
