using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Windows.UI.ViewManagement;
using Windows.Foundation;

namespace CloudflareOne_Fluent.Controls;

public sealed partial class CloudConnectionVisual : UserControl
{
    private readonly UISettings _uiSettings = new();
    private readonly AccessibilitySettings _accessibility = new();
    private readonly List<(UIElement Element, CompositionAnimation Animation)> _animations = [];
    private CompositionScopedBatch? _entranceBatch;
    private bool _loaded;
    private bool _particlesVisible;

    public static readonly DependencyProperty IsConnectedProperty = DependencyProperty.Register(
        nameof(IsConnected), typeof(bool), typeof(CloudConnectionVisual), new PropertyMetadata(false, StateChanged));
    public static readonly DependencyProperty IsTransitioningProperty = DependencyProperty.Register(
        nameof(IsTransitioning), typeof(bool), typeof(CloudConnectionVisual), new PropertyMetadata(false, StateChanged));
    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress), typeof(double), typeof(CloudConnectionVisual), new PropertyMetadata(double.NaN,
            (sender, _) => ((CloudConnectionVisual)sender).UpdateProgress()));

    public bool IsConnected { get => (bool)GetValue(IsConnectedProperty); set => SetValue(IsConnectedProperty, value); }
    public bool IsTransitioning { get => (bool)GetValue(IsTransitioningProperty); set => SetValue(IsTransitioningProperty, value); }
    public double Progress { get => (double)GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }

    public CloudConnectionVisual()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        RegisterPropertyChangedCallback(VisibilityProperty, (_, _) =>
        {
            if (Visibility == Visibility.Visible) UpdateState();
            else { _particlesVisible = false; StopAnimations(); }
        });
    }

    private static void StateChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args) =>
        ((CloudConnectionVisual)sender).UpdateState();

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        if (_loaded) return;
        _loaded = true;
        _uiSettings.AnimationsEnabledChanged += AnimationsChanged;
        _uiSettings.ColorValuesChanged += ColorsChanged;
        UpdateState();
    }

    private void OnUnloaded(object sender, RoutedEventArgs args)
    {
        _loaded = false;
        _particlesVisible = false;
        _uiSettings.AnimationsEnabledChanged -= AnimationsChanged;
        _uiSettings.ColorValuesChanged -= ColorsChanged;
        StopAnimations();
    }

    private void AnimationsChanged(UISettings sender, UISettingsAnimationsEnabledChangedEventArgs args) =>
        DispatcherQueue.TryEnqueue(UpdateState);

    private void ColorsChanged(UISettings sender, object args) =>
        DispatcherQueue.TryEnqueue(UpdateState);

    private void UpdateState()
    {
        if (!_loaded || Visibility != Visibility.Visible) return;
        var showParticles = !IsConnected && !IsTransitioning && !_accessibility.HighContrast;
        var enterParticles = showParticles && !_particlesVisible;
        _particlesVisible = showParticles;
        StopAnimations();
        VisualStateManager.GoToState(this, IsTransitioning ? "Connecting" : IsConnected ? "Connected" : "Disconnected", false);
        UpdateProgress();
        TransitionRing.Visibility = IsTransitioning && _uiSettings.AnimationsEnabled ? Visibility.Visible : Visibility.Collapsed;
        ConnectingTrack.Visibility = IsTransitioning && !_uiSettings.AnimationsEnabled ? Visibility.Visible : Visibility.Collapsed;
        Particles.Visibility = showParticles ? Visibility.Visible : Visibility.Collapsed;
        if (!_uiSettings.AnimationsEnabled) return;

        var compositor = ElementCompositionPreview.GetElementVisual(this).Compositor;
        if (IsTransitioning)
        {
            var rotation = compositor.CreateScalarKeyFrameAnimation();
            rotation.Target = "Rotation";
            rotation.Duration = TimeSpan.FromSeconds(1.8);
            rotation.IterationBehavior = AnimationIterationBehavior.Forever;
            rotation.InsertKeyFrame(0, 0);
            rotation.InsertKeyFrame(1, 360);
            TransitionRing.CenterPoint = new Vector3(94, 94, 0);
            TransitionRing.StartAnimation(rotation);
            _animations.Add((TransitionRing, rotation));
            return;
        }
        if (Particles.Visibility != Visibility.Visible) return;
        if (enterParticles) StartParticleEntrance(compositor);
        else StartFloatingParticles(compositor);
    }

    private void UpdateProgress()
    {
        var known = double.IsFinite(Progress);
        var percent = known ? Math.Clamp(Progress, 0, 99) : 45;
        CloudFillClip.Rect = new Rect(0, 81 - 76 * percent / 100, 148, 104);
        ProgressText.Text = known ? $"~{percent:0}%" : "";
        ProgressText.Visibility = IsTransitioning && known ? Visibility.Visible : Visibility.Collapsed;
    }

    private void StartParticleEntrance(Compositor compositor)
    {
        _entranceBatch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
        _entranceBatch.Completed += ParticleEntranceCompleted;
        using var easing = compositor.CreateCubicBezierEasingFunction(new Vector2(0.16f, 1), new Vector2(0.3f, 1));
        for (var i = 0; i < Particles.Children.Count; i++)
        {
            var particle = Particles.Children[i];
            var position = new Vector2((float)Canvas.GetLeft(particle) + 2.5f, (float)Canvas.GetTop(particle) + 2.5f);
            var outside = Vector2.Normalize(position - new Vector2(120, 112)) * (70 + i % 4 * 12);
            var animation = compositor.CreateVector3KeyFrameAnimation();
            animation.Target = "Translation";
            animation.Duration = TimeSpan.FromMilliseconds(650 + i % 4 * 60);
            animation.DelayTime = TimeSpan.FromMilliseconds(i % 5 * 35);
            animation.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
            animation.InsertKeyFrame(0, new Vector3(outside, 0));
            animation.InsertKeyFrame(1, Vector3.Zero, easing);
            particle.StartAnimation(animation);
            _animations.Add((particle, animation));
        }
        _entranceBatch.End();
    }

    private void ParticleEntranceCompleted(object sender, CompositionBatchCompletedEventArgs args)
    {
        if (!ReferenceEquals(sender, _entranceBatch)) return;
        StopAnimations();
        if (_loaded && _particlesVisible && _uiSettings.AnimationsEnabled)
            StartFloatingParticles(ElementCompositionPreview.GetElementVisual(this).Compositor);
    }

    private void StartFloatingParticles(Compositor compositor)
    {
        using var easing = compositor.CreateCubicBezierEasingFunction(new Vector2(0.42f, 0), new Vector2(0.58f, 1));
        for (var i = 0; i < Particles.Children.Count; i++)
        {
            var particle = Particles.Children[i];
            var animation = compositor.CreateVector3KeyFrameAnimation();
            animation.Target = "Translation";
            animation.Duration = TimeSpan.FromSeconds(4.8 + i % 5 * 0.7);
            animation.DelayTime = TimeSpan.FromMilliseconds(i * 137 % 1300);
            animation.IterationBehavior = AnimationIterationBehavior.Forever;
            animation.InsertKeyFrame(0, Vector3.Zero);
            animation.InsertKeyFrame(0.5f, new Vector3(i % 2 == 0 ? 3 : -3, i % 3 == 0 ? -7 : 5, 0), easing);
            animation.InsertKeyFrame(1, Vector3.Zero, easing);
            particle.StartAnimation(animation);
            _animations.Add((particle, animation));
        }
    }

    private void StopAnimations()
    {
        if (_entranceBatch is not null)
        {
            _entranceBatch.Completed -= ParticleEntranceCompleted;
            _entranceBatch.Dispose();
            _entranceBatch = null;
        }
        foreach (var (particle, animation) in _animations)
        {
            particle.StopAnimation(animation);
            particle.Translation = Vector3.Zero;
            animation.Dispose();
        }
        TransitionRing.Rotation = 0;
        _animations.Clear();
    }
}
