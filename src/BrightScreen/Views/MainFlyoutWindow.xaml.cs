using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using BrightScreen.ViewModels;

namespace BrightScreen.Views;

public partial class MainFlyoutWindow : Window
{
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    private DateTime _lastDeactivatedUtc = DateTime.MinValue;
    private DateTime _lastShownUtc = DateTime.MinValue;
    private bool _manuallyMoved;
    private bool _isClosingAnimation;
    private RadialGradientBrush? _spotlightBrush;

    public bool SuppressAutoHide { get; set; }
    public bool AllowRealClose { get; set; }

    public MainFlyoutWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;

        InitializeSpotlightBrush();
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        viewModel.ThemeChangedVisual += () =>
        {
            InitializeSpotlightBrush();
            PlayThemeShimmer();
        };

        SizeChanged += (_, _) =>
        {
            if (IsVisible && WindowState == WindowState.Normal)
            {
                if (!_manuallyMoved) PositionAboveTaskbar();
                else ClampInsideWorkArea();
            }
        };

        StateChanged += (_, _) =>
        {
            if (WindowState == WindowState.Normal)
            {
                _isClosingAnimation = false;
                RootContainer.BeginAnimation(OpacityProperty, null);
                RootContainer.Opacity = 1.0;
                RootScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                RootScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                RootScale.ScaleX = 1.0;
                RootScale.ScaleY = 1.0;
                RootTranslate.BeginAnimation(TranslateTransform.YProperty, null);
                RootTranslate.Y = 0.0;
                if (!_manuallyMoved) PositionAboveTaskbar();
                else ClampInsideWorkArea();
            }
        };
    }

    private void InitializeSpotlightBrush()
    {
        var color = System.Windows.Media.Color.FromArgb(40, 255, 255, 255);
        if (System.Windows.Application.Current?.TryFindResource("SpotlightColor") is System.Windows.Media.Color themeColor)
        {
            color = themeColor;
        }

        _spotlightBrush = new RadialGradientBrush
        {
            RadiusX = 0.42,
            RadiusY = 0.34,
            GradientStops = new GradientStopCollection
            {
                new GradientStop(color, 0.0),
                new GradientStop(System.Windows.Media.Color.FromArgb((byte)(color.A / 3), color.R, color.G, color.B), 0.48),
                new GradientStop(System.Windows.Media.Color.FromArgb(0, color.R, color.G, color.B), 1.0)
            }
        };
        SpotlightLayer.Background = _spotlightBrush;
    }

    private void Window_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_spotlightBrush is null || RootBorder.ActualWidth <= 10 || RootBorder.ActualHeight <= 10) return;

        var pos = e.GetPosition(RootBorder);
        double nx = System.Math.Clamp(pos.X / RootBorder.ActualWidth, 0.0, 1.0);
        double ny = System.Math.Clamp(pos.Y / RootBorder.ActualHeight, 0.0, 1.0);
        var pt = new System.Windows.Point(nx, ny);
        _spotlightBrush.Center = pt;
        _spotlightBrush.GradientOrigin = pt;

        if (SpotlightLayer.Opacity < 0.95)
        {
            SpotlightLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(200)));
        }
    }

    private void Window_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        SpotlightLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(280)));
    }

    private void LogoBadge_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        var tilt = new DoubleAnimation(0, 10, TimeSpan.FromMilliseconds(170))
        {
            AutoReverse = true,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        LogoRotate.BeginAnimation(RotateTransform.AngleProperty, tilt);
    }

    private void FluidSlider_DragStateChanged(string parameterTag, bool isDragging)
    {
        ScaleTransform? target = parameterTag switch
        {
            "Brightness" => BrightnessTextScale,
            "Contrast" => ContrastTextScale,
            _ => null
        };
        if (target is null) return;

        double scale = isDragging ? 1.14 : 1.0;
        var dur = TimeSpan.FromMilliseconds(140);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        target.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(scale, dur) { EasingFunction = ease });
        target.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(scale, dur) { EasingFunction = ease });
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsDrawerExpanded) && DataContext is MainViewModel vm && vm.IsDrawerExpanded)
        {
            PlayDrawerRevealAnimation();
        }
    }

    private void FluidSlider_RightClickReset(string parameterTag)
    {
        if (DataContext is MainViewModel vm)
        {
            vm.ResetSingleParameter(parameterTag);
        }
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && e.OriginalSource is not System.Windows.Controls.Button)
        {
            var cur = e.OriginalSource as DependencyObject;
            while (cur is not null)
            {
                if (cur is System.Windows.Controls.Button) return;
                cur = VisualTreeHelper.GetParent(cur);
            }
            _manuallyMoved = true;
            DragMove();
        }
    }

    public void ToggleNearTray()
    {
        if ((!IsVisible || WindowState == WindowState.Minimized) && (DateTime.UtcNow - _lastDeactivatedUtc).TotalMilliseconds < 220)
        {
            return;
        }

        if (IsVisible && WindowState != WindowState.Minimized)
        {
            MinimizeOrHide();
        }
        else
        {
            _manuallyMoved = false;
            ShowNearTray();
        }
    }

    /// <summary>
    /// When ShowInTaskbar is enabled, minimizes cleanly to the Windows Taskbar so BrightScreen
    /// stays visible as a standalone Windows app in Taskbar, Alt+Tab, and Task Manager Apps.
    /// When ShowInTaskbar is disabled, hides smoothly to the System Tray.
    /// </summary>
    public void MinimizeOrHide()
    {
        if (DataContext is MainViewModel vm && vm.ShowInTaskbar)
        {
            _isClosingAnimation = false;
            WindowState = WindowState.Minimized;
            return;
        }

        HideSmoothly();
    }

    public void ShowNearTray()
    {
        _isClosingAnimation = false;
        _lastShownUtc = DateTime.UtcNow;
        bool wasMinimized = WindowState == WindowState.Minimized;

        RootContainer.BeginAnimation(OpacityProperty, null);
        RootContainer.Opacity = 1.0;

        if (!IsVisible)
        {
            Show();
        }
        if (wasMinimized)
        {
            WindowState = WindowState.Normal;
        }

        UpdateLayout();
        if (!_manuallyMoved) PositionAboveTaskbar();
        else ClampInsideWorkArea();

        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            SetForegroundWindow(hwnd);
        }

        Activate();
        PlayEntranceAnimation();
    }

    public void HideSmoothly()
    {
        if (!IsVisible || _isClosingAnimation) return;
        _isClosingAnimation = true;

        var dur = TimeSpan.FromMilliseconds(140);
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };

        var slide = new DoubleAnimation(0, 12, dur) { EasingFunction = ease };
        var fade = new DoubleAnimation(1.0, 0.0, dur) { EasingFunction = ease };
        var scaleX = new DoubleAnimation(1.0, 0.97, dur) { EasingFunction = ease };
        var scaleY = new DoubleAnimation(1.0, 0.97, dur) { EasingFunction = ease };

        fade.Completed += (_, _) =>
        {
            if (_isClosingAnimation)
            {
                _isClosingAnimation = false;
                Hide();
            }
        };

        RootTranslate.BeginAnimation(TranslateTransform.YProperty, slide);
        RootScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleX);
        RootScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleY);
        RootContainer.BeginAnimation(OpacityProperty, fade);
    }

    private void PositionAboveTaskbar()
    {
        var workArea = SystemParameters.WorkArea;
        double width = ActualWidth > 0 ? ActualWidth : Width;
        double height = ActualHeight > 0 ? ActualHeight : 395;

        Left = System.Math.Max(workArea.Left + 4, workArea.Right - width - 2);
        Top = System.Math.Max(workArea.Top + 4, workArea.Bottom - height);
    }

    private void ClampInsideWorkArea()
    {
        var workArea = SystemParameters.WorkArea;
        double width = ActualWidth > 0 ? ActualWidth : Width;
        double height = ActualHeight > 0 ? ActualHeight : 395;

        if (Left + width > workArea.Right) Left = System.Math.Max(workArea.Left + 4, workArea.Right - width - 2);
        if (Top + height > workArea.Bottom) Top = System.Math.Max(workArea.Top + 4, workArea.Bottom - height);
    }

    private void PlayEntranceAnimation()
    {
        var dur = TimeSpan.FromMilliseconds(240);
        var ease = new ExponentialEase { Exponent = 4.5, EasingMode = EasingMode.EaseOut };

        RootTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(20, 0, dur) { EasingFunction = ease });
        RootScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.955, 1.0, dur) { EasingFunction = ease });
        RootScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.955, 1.0, dur) { EasingFunction = ease });
        RootContainer.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(190)) { EasingFunction = ease });
    }

    private void PlayDrawerRevealAnimation()
    {
        var dur = TimeSpan.FromMilliseconds(240);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        DrawerTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-12, 0, dur) { EasingFunction = ease });
        DrawerContent.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, dur) { EasingFunction = ease });
    }

    private void PlayThemeShimmer()
    {
        if (!IsVisible) return;
        var fade = new DoubleAnimation(0.76, 1.0, TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        RootContainer.BeginAnimation(OpacityProperty, fade);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!AllowRealClose)
        {
            e.Cancel = true;
            HideSmoothly();
            return;
        }
        base.OnClosing(e);
    }

    private void Window_Deactivated(object? sender, EventArgs e)
    {
        if (SuppressAutoHide) return;
        if ((DateTime.UtcNow - _lastShownUtc).TotalMilliseconds < 320) return;
        if (DataContext is MainViewModel vm && (vm.IsPinned || vm.ShowInTaskbar)) return;

        _lastDeactivatedUtc = DateTime.UtcNow;
        HideSmoothly();
    }

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            MinimizeOrHide();
            e.Handled = true;
        }
    }
}
