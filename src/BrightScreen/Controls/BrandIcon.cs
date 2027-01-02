using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using BrightScreen.Core.Models;

namespace BrightScreen.Controls;

/// <summary>
/// Pure GPU-rendered WPF vector Brand Icon matching both Warm Sun and Monochrome Glass squircle
/// designs with infinite resolution sharpness at every DPI (100%..300% / 4K).
/// </summary>
public sealed class BrandIcon : Grid
{
    public static readonly DependencyProperty VariantProperty =
        DependencyProperty.Register(nameof(Variant), typeof(AppIconVariant), typeof(BrandIcon),
            new PropertyMetadata(AppIconVariant.WarmSun, OnVariantChanged));

    public AppIconVariant Variant
    {
        get => (AppIconVariant)GetValue(VariantProperty);
        set => SetValue(VariantProperty, value);
    }

    private readonly Border _shell;
    private readonly Border _sheen;
    private readonly System.Windows.Shapes.Path _raysPath;
    private readonly Ellipse _innerRing;

    public BrandIcon()
    {
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;

        _shell = new Border
        {
            CornerRadius = new CornerRadius(11),
            BorderThickness = new Thickness(1.2),
            SnapsToDevicePixels = true
        };

        _sheen = new Border
        {
            CornerRadius = new CornerRadius(10),
            IsHitTestVisible = false
        };

        var canvas = new Viewbox
        {
            Stretch = Stretch.Uniform,
            Margin = new Thickness(5),
            Child = BuildSunVector(out _raysPath, out _innerRing)
        };

        Children.Add(_shell);
        Children.Add(_sheen);
        Children.Add(canvas);

        SizeChanged += (_, _) =>
        {
            double minSide = System.Math.Min(ActualWidth, ActualHeight);
            if (minSide > 4)
            {
                double r = System.Math.Round(minSide * 0.285);
                _shell.CornerRadius = new CornerRadius(r);
                _sheen.CornerRadius = new CornerRadius(System.Math.Max(2, r - 1));
                canvas.Margin = new Thickness(System.Math.Max(3, minSide * 0.13));
            }
        };

        ApplyVariantVisuals(Variant);
    }

    private static Grid BuildSunVector(out System.Windows.Shapes.Path raysPath, out Ellipse innerRing)
    {
        var g = new Grid { Width = 100, Height = 100 };

        // Exact 12-petal scalloped sun ring geometry on a 100x100 coordinate canvas
        const double cx = 50.0, cy = 50.0;
        const int petals = 12;
        const double rOuter = 45.0;
        const double rValley = 33.5;

        var fig = new PathFigure { IsClosed = true, IsFilled = false };
        var pts = new System.Windows.Point[petals * 2];
        for (int i = 0; i < petals * 2; i++)
        {
            double ang = (i * System.Math.PI / petals) - (System.Math.PI / 2.0);
            double r = (i % 2 == 0) ? rOuter : rValley;
            pts[i] = new System.Windows.Point(cx + System.Math.Cos(ang) * r, cy + System.Math.Sin(ang) * r);
        }

        fig.StartPoint = pts[0];
        var seg = new PolyLineSegment(pts.Skip(1), isStroked: true);
        fig.Segments.Add(seg);

        var geom = new PathGeometry();
        geom.Figures.Add(fig);
        geom.Freeze();

        raysPath = new System.Windows.Shapes.Path
        {
            Data = geom,
            StrokeThickness = 5.4,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        };

        innerRing = new Ellipse
        {
            Width = 52,
            Height = 52,
            StrokeThickness = 5.4,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = System.Windows.VerticalAlignment.Center
        };

        g.Children.Add(raysPath);
        g.Children.Add(innerRing);
        return g;
    }

    private static void OnVariantChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is BrandIcon icon)
        {
            icon.ApplyVariantVisuals((AppIconVariant)e.NewValue);
        }
    }

    private void ApplyVariantVisuals(AppIconVariant variant)
    {
        if (variant == AppIconVariant.MonochromeGlass)
        {
            var bg = new LinearGradientBrush(
                System.Windows.Media.Color.FromArgb(248, 152, 157, 166),
                System.Windows.Media.Color.FromArgb(248, 86, 91, 100),
                new System.Windows.Point(0, 0),
                new System.Windows.Point(1, 1));
            bg.Freeze();
            _shell.Background = bg;

            var rim = new SolidColorBrush(System.Windows.Media.Color.FromArgb(240, 214, 218, 226));
            rim.Freeze();
            _shell.BorderBrush = rim;

            var sheen = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(System.Windows.Media.Color.FromArgb(72, 255, 255, 255), 0.0),
                    new GradientStop(System.Windows.Media.Color.FromArgb(14, 255, 255, 255), 0.44),
                    new GradientStop(System.Windows.Media.Color.FromArgb(0, 255, 255, 255), 1.0)
                },
                new System.Windows.Point(0, 0),
                new System.Windows.Point(0, 1));
            sheen.Freeze();
            _sheen.Background = sheen;

            var white = new SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 255, 255));
            white.Freeze();
            _raysPath.Stroke = white;
            _innerRing.Stroke = white;
        }
        else
        {
            var bg = new LinearGradientBrush(
                System.Windows.Media.Color.FromRgb(254, 234, 208),
                System.Windows.Media.Color.FromRgb(242, 204, 158),
                new System.Windows.Point(0, 0),
                new System.Windows.Point(1, 1));
            bg.Freeze();
            _shell.Background = bg;

            var rim = new SolidColorBrush(System.Windows.Media.Color.FromRgb(224, 166, 98));
            rim.Freeze();
            _shell.BorderBrush = rim;

            var sheen = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(System.Windows.Media.Color.FromArgb(95, 255, 253, 248), 0.0),
                    new GradientStop(System.Windows.Media.Color.FromArgb(18, 255, 250, 240), 0.46),
                    new GradientStop(System.Windows.Media.Color.FromArgb(0, 255, 255, 255), 1.0)
                },
                new System.Windows.Point(0, 0),
                new System.Windows.Point(0, 1));
            sheen.Freeze();
            _sheen.Background = sheen;

            var amber = new SolidColorBrush(System.Windows.Media.Color.FromRgb(216, 110, 6));
            amber.Freeze();
            _raysPath.Stroke = amber;
            _innerRing.Stroke = amber;
        }
    }
}
