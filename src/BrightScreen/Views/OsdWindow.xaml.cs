using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace BrightScreen.Views;

public partial class OsdWindow : Window
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

    private readonly DispatcherTimer _hideTimer;
    private readonly TranslateTransform _pillTranslate = new();

    public OsdWindow()
    {
        InitializeComponent();
        PillBorder.RenderTransform = _pillTranslate;
        _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1350) };
        _hideTimer.Tick += (_, _) =>
        {
            _hideTimer.Stop();
            FadeOutAndHide();
        };
    }

    public void ShowMessage(string icon, int? percent, string message)
    {
        IconText.Text = icon;
        LabelText.Text = message;

        if (percent.HasValue)
        {
            BarTrack.Visibility = Visibility.Visible;
            double ratio = System.Math.Clamp(percent.Value, 0, 100) / 100.0;
            double targetW = System.Math.Max(6.0, ratio * 198.0);
            var barAnim = new DoubleAnimation(targetW, TimeSpan.FromMilliseconds(120))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            BarFill.BeginAnimation(WidthProperty, barAnim);
        }
        else
        {
            BarTrack.Visibility = Visibility.Collapsed;
        }

        var work = SystemParameters.WorkArea;
        Left = work.Left + (work.Width - Width) / 2.0;
        Top = work.Bottom - Height - 36;

        bool wasHidden = !IsVisible;
        if (wasHidden)
        {
            Show();
            ApplyNonActivatingExStyle();
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            _pillTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
            PillBorder.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
        }
        else
        {
            PillBorder.BeginAnimation(OpacityProperty, null);
            PillBorder.Opacity = 1.0;
        }

        _hideTimer.Stop();
        _hideTimer.Start();
    }

    private void ApplyNonActivatingExStyle()
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            SetWindowLong(hwnd, GWL_EXSTYLE, exStyle | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
        }
    }

    private void FadeOutAndHide()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var anim = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease };
        _pillTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, 8, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
        anim.Completed += (_, _) =>
        {
            if (!_hideTimer.IsEnabled)
            {
                Hide();
            }
        };
        PillBorder.BeginAnimation(OpacityProperty, anim);
    }
}
