using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace CloudflareOne_Fluent.Controls;

public sealed partial class MetricTile : UserControl
{
    private readonly List<(DateTime Time, double Value)> _history = [];
    private DateTime _lastSample;
    private double? _maximum;
    public void AddSample(double? sample, double? maximum = null)
    {
        if (sample is null || !double.IsFinite(sample.Value))
        {
            _history.Clear();
            HistoryHost.Visibility = Visibility.Collapsed;
            return;
        }
        var now = DateTime.UtcNow;
        if (now - _lastSample > TimeSpan.FromSeconds(20)) _history.Clear();
        _lastSample = now;
        _maximum = maximum;
        _history.Add((now, Math.Max(0, sample.Value)));
        var cutoff = now.AddSeconds(-60);
        while (_history.Count > 1 && _history[1].Time <= cutoff)
            _history.RemoveAt(0);
        HistoryHost.Visibility = Visibility.Visible;
        AutomationProperties.SetAutomationId(HistoryHost, $"{Label.Replace(" ", "")}HistoryChart");
        AutomationProperties.SetName(HistoryHost, $"{Label} history, last 60 seconds, current value {Value}");
        AutomationProperties.SetHelpText(HistoryHost, $"{_history.Count} measured samples. Last sample {now.ToLocalTime():T}.");
        ToolTipService.SetToolTip(HistoryHost, $"{Label}: {Value} - {now.ToLocalTime():T}");
        if (IsLoaded) DrawHistory();
    }

    private void DrawHistory()
    {
        var width = HistoryCanvas.ActualWidth;
        var height = HistoryCanvas.ActualHeight;
        var inset = HistoryLine.StrokeThickness;
        if (_history.Count == 0 || width <= inset * 2 || height <= inset * 2) return;
        HistoryCanvas.Clip = new RectangleGeometry { Rect = new Rect(0, 0, width, height) };
        var start = _history[^1].Time.AddSeconds(-60);
        var samples = _history.ToArray();
        if (samples.Length > 1 && samples[0].Time < start)
        {
            var before = samples[0];
            var after = samples[1];
            var fraction = (start - before.Time).TotalSeconds / (after.Time - before.Time).TotalSeconds;
            samples[0] = (start, before.Value + (after.Value - before.Value) * fraction);
        }
        var maximum = _maximum ?? Math.Max(1, samples.Max(point => point.Value) * 1.1);
        var plotWidth = width - inset * 2;
        var plotHeight = height - inset * 2;
        var points = samples.Select(point => new Point(
            inset + Math.Clamp((point.Time - start).TotalSeconds / 60, 0, 1) * plotWidth,
            inset + (1 - Math.Clamp(point.Value / maximum, 0, 1)) * plotHeight)).ToArray();
        var line = new PathFigure { StartPoint = points[0], IsFilled = false };
        var segment = new PolyLineSegment();
        foreach (var point in points.Skip(1)) segment.Points.Add(point);
        line.Segments.Add(segment);
        var geometry = new PathGeometry();
        geometry.Figures.Add(line);
        HistoryLine.Data = geometry;

        var baseline = height - inset;
        var area = new PathFigure { StartPoint = new Point(points[0].X, baseline), IsClosed = true };
        var areaSegment = new PolyLineSegment();
        foreach (var point in points) areaSegment.Points.Add(point);
        areaSegment.Points.Add(new Point(points[^1].X, baseline));
        area.Segments.Add(areaSegment);
        var fill = new PathGeometry();
        fill.Figures.Add(area);
        HistoryArea.Data = fill;
    }

    private void HistoryHost_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.NewSize.Width > 2) HistoryCanvas.Height = (e.NewSize.Width - 2) * 86 / 268;
    }

    private void HistoryCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => DrawHistory();

    private void ApplyChartTheme()
    {
        var highContrast = new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast;
        var brush = highContrast
            ? (SolidColorBrush)Application.Current.Resources["TextFillColorPrimaryBrush"]
            : HistoryBrush ?? (SolidColorBrush)Application.Current.Resources["AccentFillColorDefaultBrush"];
        HistoryLine.Stroke = brush;
        var top = brush.Color;
        top.A = 102;
        var bottom = top;
        bottom.A = 0;
        var fill = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        fill.GradientStops.Add(new GradientStop { Color = top, Offset = 0 });
        fill.GradientStops.Add(new GradientStop { Color = bottom, Offset = 1 });
        HistoryArea.Fill = highContrast ? null : fill;
    }
    public static readonly DependencyProperty LabelProperty =
        DependencyProperty.Register(nameof(Label), typeof(string), typeof(MetricTile), new PropertyMetadata(""));

    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.Register(nameof(Value), typeof(string), typeof(MetricTile), new PropertyMetadata("—"));

    public static readonly DependencyProperty HistoryBrushProperty =
        DependencyProperty.Register(nameof(HistoryBrush), typeof(SolidColorBrush), typeof(MetricTile),
            new PropertyMetadata(null, (sender, _) => ((MetricTile)sender).ApplyChartTheme()));

    public static readonly DependencyProperty ShowDotProperty =
        DependencyProperty.Register(nameof(ShowDot), typeof(bool), typeof(MetricTile), new PropertyMetadata(true));

    public static readonly DependencyProperty ToneProperty =
        DependencyProperty.Register(nameof(Tone), typeof(int), typeof(MetricTile), new PropertyMetadata(0));

    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public string Value { get => (string)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public SolidColorBrush? HistoryBrush { get => (SolidColorBrush?)GetValue(HistoryBrushProperty); set => SetValue(HistoryBrushProperty, value); }
    public bool ShowDot { get => (bool)GetValue(ShowDotProperty); set => SetValue(ShowDotProperty, value); }
    public int Tone { get => (int)GetValue(ToneProperty); set => SetValue(ToneProperty, value); }

    public MetricTile()
    {
        InitializeComponent();
        Loaded += (_, _) => { ApplyChartTheme(); DrawHistory(); };
        Unloaded += (_, _) => { HistoryLine.Data = null; HistoryArea.Data = null; };
        ActualThemeChanged += (_, _) => ApplyChartTheme();
    }

    public static Visibility ToneMatch(int current, int expected) => current == expected ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility InvertVisibility(bool flag) => flag ? Visibility.Collapsed : Visibility.Visible;
    public static string ToneDescription(int tone) => tone switch { 1 => "Normal", 2 => "Elevated", 3 => "High", _ => "Not available" };
    public static string AccessibleName(string label, string value, int tone, bool showDot) =>
        $"{label}: {value}" + (showDot ? $" - {ToneDescription(tone)}" : "");
}
