using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace BrightScreen.Controls;

/// <summary>
/// Premium VSync-interpolated continuous slider ("plavuyushiy") with critically-damped
/// liquid glide physics, luminous glowing gradient fill bar, GPU-composited thumb scale +
/// double-ring radial drag aura, beveled glass track groove, and zero discrete stepping.
/// </summary>
public sealed class FluidSlider : System.Windows.Controls.Control
{
    public static readonly DependencyProperty MinimumProperty =
        DependencyProperty.Register(nameof(Minimum), typeof(double), typeof(FluidSlider),
            new FrameworkPropertyMetadata(0.0, OnBoundsOrValueChanged));

    public static readonly DependencyProperty MaximumProperty =
        DependencyProperty.Register(nameof(Maximum), typeof(double), typeof(FluidSlider),
            new FrameworkPropertyMetadata(100.0, OnBoundsOrValueChanged));

    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.Register(nameof(Value), typeof(double), typeof(FluidSlider),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnExternalValueChanged));

    public static readonly DependencyProperty TrackBrushProperty =
        DependencyProperty.Register(nameof(TrackBrush), typeof(System.Windows.Media.Brush), typeof(FluidSlider),
            new PropertyMetadata(null));

    public static readonly DependencyProperty FillBrushProperty =
        DependencyProperty.Register(nameof(FillBrush), typeof(System.Windows.Media.Brush), typeof(FluidSlider),
            new PropertyMetadata(null));

    public static readonly DependencyProperty AccentBrushProperty =
        DependencyProperty.Register(nameof(AccentBrush), typeof(System.Windows.Media.Brush), typeof(FluidSlider),
            new PropertyMetadata(null));

    public static readonly DependencyProperty GlowColorProperty =
        DependencyProperty.Register(nameof(GlowColor), typeof(System.Windows.Media.Color), typeof(FluidSlider),
            new PropertyMetadata(System.Windows.Media.Colors.Transparent));

    public static readonly DependencyProperty IsFullTrackGradientProperty =
        DependencyProperty.Register(nameof(IsFullTrackGradient), typeof(bool), typeof(FluidSlider),
            new PropertyMetadata(false));

    public static readonly DependencyProperty WheelStepProperty =
        DependencyProperty.Register(nameof(WheelStep), typeof(double), typeof(FluidSlider),
            new PropertyMetadata(3.0));

    public static readonly DependencyProperty ParameterTagProperty =
        DependencyProperty.Register(nameof(ParameterTag), typeof(string), typeof(FluidSlider),
            new PropertyMetadata(string.Empty));

    public double Minimum
    {
        get => (double)GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public System.Windows.Media.Brush? TrackBrush
    {
        get => (System.Windows.Media.Brush?)GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    public System.Windows.Media.Brush? FillBrush
    {
        get => (System.Windows.Media.Brush?)GetValue(FillBrushProperty);
        set => SetValue(FillBrushProperty, value);
    }

    public System.Windows.Media.Brush? AccentBrush
    {
        get => (System.Windows.Media.Brush?)GetValue(AccentBrushProperty);
        set => SetValue(AccentBrushProperty, value);
    }

    public System.Windows.Media.Color GlowColor
    {
        get => (System.Windows.Media.Color)GetValue(GlowColorProperty);
        set => SetValue(GlowColorProperty, value);
    }

    public bool IsFullTrackGradient
    {
        get => (bool)GetValue(IsFullTrackGradientProperty);
        set => SetValue(IsFullTrackGradientProperty, value);
    }

    public double WheelStep
    {
        get => (double)GetValue(WheelStepProperty);
        set => SetValue(WheelStepProperty, value);
    }

    public string ParameterTag
    {
        get => (string)GetValue(ParameterTagProperty);
        set => SetValue(ParameterTagProperty, value);
    }

    public event Action<string>? RightClickResetRequested;
    public event Action<string, bool>? DragStateChanged;

    private Border? _trackHost;
    private Border? _trackBg;
    private Border? _activeFill;
    private DropShadowEffect? _fillGlowEffect;
    private Ellipse? _thumbGlow;
    private Ellipse? _thumbOuterRing;
    private ScaleTransform? _thumbScale;
    private TranslateTransform? _thumbTranslate;

    private double _visualValue;
    private double _targetValue;
    private bool _isDragging;
    private bool _isUserDrivenMotion;
    private bool _suppressExternalSync;
    private bool _isRenderingHooked;
    private long _lastFrameTicks;
    private bool _initialized;

    static FluidSlider()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(FluidSlider), new FrameworkPropertyMetadata(typeof(FluidSlider)));
    }

    public FluidSlider()
    {
        Height = 30;
        Cursor = System.Windows.Input.Cursors.Hand;
        Focusable = true;
        Loaded += (_, _) =>
        {
            _visualValue = Clamp(Value);
            _targetValue = _visualValue;
            _initialized = true;
            UpdateVisualGeometry();
        };
        Unloaded += (_, _) => UnhookRendering();
        SizeChanged += (_, _) => UpdateVisualGeometry();
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _trackHost = GetTemplateChild("PART_TrackHost") as Border;
        _trackBg = GetTemplateChild("PART_TrackBg") as Border;
        _activeFill = GetTemplateChild("PART_ActiveFill") as Border;
        _fillGlowEffect = GetTemplateChild("PART_FillGlow") as DropShadowEffect;
        _thumbGlow = GetTemplateChild("PART_ThumbGlow") as Ellipse;
        _thumbOuterRing = GetTemplateChild("PART_ThumbOuterRing") as Ellipse;
        _thumbScale = GetTemplateChild("PART_ThumbScale") as ScaleTransform;
        _thumbTranslate = GetTemplateChild("PART_ThumbTranslate") as TranslateTransform;

        _visualValue = Clamp(Value);
        _targetValue = _visualValue;
        _initialized = true;
        UpdateVisualGeometry();
    }

    private static void OnBoundsOrValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FluidSlider slider)
        {
            slider.UpdateVisualGeometry();
        }
    }

    private static void OnExternalValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FluidSlider slider || slider._suppressExternalSync) return;

        double next = slider.Clamp((double)e.NewValue);
        if (!slider._initialized || !slider.IsVisible)
        {
            slider._visualValue = next;
            slider._targetValue = next;
            slider.UpdateVisualGeometry();
            return;
        }

        if (!slider._isDragging)
        {
            double span = System.Math.Max(0.0001, slider.Maximum - slider.Minimum);
            if (System.Math.Abs(next - slider._visualValue) / span > 0.012)
            {
                slider._targetValue = next;
                slider._isUserDrivenMotion = false;
                slider.HookRendering();
            }
            else
            {
                slider._visualValue = next;
                slider._targetValue = next;
                slider.UpdateVisualGeometry();
            }
        }
    }

    protected override void OnMouseEnter(System.Windows.Input.MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        if (!_isDragging)
        {
            AnimateThumbInteraction(scale: 1.15, glowOpacity: 0.28, ringOpacity: 0.34, trackHeight: 7.0, fillGlowBlur: 12.0, fillGlowOpacity: 0.56);
        }
    }

    protected override void OnMouseLeave(System.Windows.Input.MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (!_isDragging)
        {
            AnimateThumbInteraction(scale: 1.0, glowOpacity: 0.0, ringOpacity: 0.0, trackHeight: 6.0, fillGlowBlur: 7.0, fillGlowOpacity: 0.34);
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        CaptureMouse();
        _isDragging = true;
        _isUserDrivenMotion = true;
        DragStateChanged?.Invoke(ParameterTag, true);

        _targetValue = PositionToValue(e.GetPosition(this).X);
        AnimateThumbInteraction(scale: 1.28, glowOpacity: 0.52, ringOpacity: 0.68, trackHeight: 8.0, fillGlowBlur: 16.0, fillGlowOpacity: 0.78);
        HookRendering();
        e.Handled = true;
    }

    protected override void OnMouseMove(System.Windows.Input.MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_isDragging) return;

        _targetValue = PositionToValue(e.GetPosition(this).X);
        _isUserDrivenMotion = true;
        HookRendering();
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_isDragging) return;

        _isDragging = false;
        ReleaseMouseCapture();
        DragStateChanged?.Invoke(ParameterTag, false);

        _targetValue = PositionToValue(e.GetPosition(this).X);
        _isUserDrivenMotion = true;
        HookRendering();

        bool over = IsMouseOver;
        AnimateThumbInteraction(
            scale: over ? 1.15 : 1.0,
            glowOpacity: over ? 0.28 : 0.0,
            ringOpacity: over ? 0.34 : 0.0,
            trackHeight: over ? 7.0 : 6.0,
            fillGlowBlur: over ? 12.0 : 7.0,
            fillGlowOpacity: over ? 0.56 : 0.34);
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(System.Windows.Input.MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_isDragging)
        {
            _isDragging = false;
            DragStateChanged?.Invoke(ParameterTag, false);
            AnimateThumbInteraction(scale: 1.0, glowOpacity: 0.0, ringOpacity: 0.0, trackHeight: 6.0, fillGlowBlur: 7.0, fillGlowOpacity: 0.34);
        }
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonDown(e);
        if (!string.IsNullOrWhiteSpace(ParameterTag))
        {
            RightClickResetRequested?.Invoke(ParameterTag);
            e.Handled = true;
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        double delta = (e.Delta > 0 ? 1.0 : -1.0) * WheelStep;
        _targetValue = Clamp((_isUserDrivenMotion ? _targetValue : _visualValue) + delta);
        _isUserDrivenMotion = true;
        HookRendering();
        e.Handled = true;
    }

    private void HookRendering()
    {
        if (_isRenderingHooked) return;
        _isRenderingHooked = true;
        _lastFrameTicks = Stopwatch.GetTimestamp();
        CompositionTarget.Rendering += OnRenderFrame;
    }

    private void UnhookRendering()
    {
        if (!_isRenderingHooked) return;
        _isRenderingHooked = false;
        CompositionTarget.Rendering -= OnRenderFrame;
    }

    private void OnRenderFrame(object? sender, EventArgs e)
    {
        long now = Stopwatch.GetTimestamp();
        double dt = (now - _lastFrameTicks) / (double)Stopwatch.Frequency;
        _lastFrameTicks = now;
        dt = System.Math.Clamp(dt, 0.001, 0.05);

        double diff = _targetValue - _visualValue;
        double span = System.Math.Max(0.0001, Maximum - Minimum);
        double epsilon = span * 0.00035;

        if (System.Math.Abs(diff) <= epsilon)
        {
            _visualValue = _targetValue;
            UpdateVisualGeometry();
            if (_isUserDrivenMotion)
            {
                CommitValueToBinding(_visualValue);
            }
            if (!_isDragging)
            {
                _isUserDrivenMotion = false;
                UnhookRendering();
            }
            return;
        }

        double lambda = _isDragging ? 30.0 : 16.0;
        double alpha = 1.0 - System.Math.Exp(-lambda * dt);
        _visualValue += diff * alpha;

        UpdateVisualGeometry();
        if (_isUserDrivenMotion)
        {
            CommitValueToBinding(_visualValue);
        }
    }

    private void CommitValueToBinding(double value)
    {
        _suppressExternalSync = true;
        try
        {
            SetCurrentValue(ValueProperty, value);
        }
        finally
        {
            _suppressExternalSync = false;
        }
    }

    private double PositionToValue(double x)
    {
        double width = ActualWidth;
        if (width <= 18) return Clamp(Value);

        const double pad = 10.0;
        double usable = System.Math.Max(1.0, width - pad * 2.0);
        double ratio = System.Math.Clamp((x - pad) / usable, 0.0, 1.0);
        return Clamp(Minimum + ratio * (Maximum - Minimum));
    }

    private void UpdateVisualGeometry()
    {
        if (_trackHost is null || _thumbTranslate is null || ActualWidth <= 18) return;

        double span = System.Math.Max(0.0001, Maximum - Minimum);
        double ratio = System.Math.Clamp((_visualValue - Minimum) / span, 0.0, 1.0);

        const double pad = 10.0;
        double usable = System.Math.Max(1.0, ActualWidth - pad * 2.0);
        double thumbCenterX = pad + ratio * usable;

        // Thumb container is 30px wide centered on thumbCenterX
        _thumbTranslate.X = thumbCenterX - 15.0;

        if (_activeFill is not null)
        {
            if (IsFullTrackGradient)
            {
                _activeFill.Visibility = Visibility.Collapsed;
            }
            else
            {
                _activeFill.Visibility = Visibility.Visible;
                _activeFill.Width = System.Math.Max(0.0, thumbCenterX);
            }
        }
    }

    private void AnimateThumbInteraction(
        double scale,
        double glowOpacity,
        double ringOpacity,
        double trackHeight,
        double fillGlowBlur,
        double fillGlowOpacity)
    {
        var dur = TimeSpan.FromMilliseconds(165);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        if (_thumbScale is not null)
        {
            _thumbScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(scale, dur) { EasingFunction = ease });
            _thumbScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(scale, dur) { EasingFunction = ease });
        }

        if (_thumbGlow is not null)
        {
            _thumbGlow.BeginAnimation(OpacityProperty, new DoubleAnimation(glowOpacity, dur) { EasingFunction = ease });
        }

        if (_thumbOuterRing is not null)
        {
            _thumbOuterRing.BeginAnimation(OpacityProperty, new DoubleAnimation(ringOpacity, dur) { EasingFunction = ease });
        }

        if (_trackBg is not null)
        {
            _trackBg.BeginAnimation(HeightProperty, new DoubleAnimation(trackHeight, dur) { EasingFunction = ease });
        }

        if (_activeFill is not null && !IsFullTrackGradient)
        {
            _activeFill.BeginAnimation(HeightProperty, new DoubleAnimation(trackHeight, dur) { EasingFunction = ease });
        }

        if (_fillGlowEffect is not null)
        {
            _fillGlowEffect.BeginAnimation(DropShadowEffect.BlurRadiusProperty, new DoubleAnimation(fillGlowBlur, dur) { EasingFunction = ease });
            _fillGlowEffect.BeginAnimation(DropShadowEffect.OpacityProperty, new DoubleAnimation(fillGlowOpacity, dur) { EasingFunction = ease });
        }
    }

    private double Clamp(double v) => System.Math.Clamp(v, Minimum, Maximum);
}
