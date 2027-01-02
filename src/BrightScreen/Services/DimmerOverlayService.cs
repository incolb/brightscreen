using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using BrightScreen.Core.Models;

namespace BrightScreen.Services;

/// <summary>
/// Manages per-monitor click-through, non-activating topmost dimmer overlays used only when
/// software brightness drops below Windows GDI's 55% gamma safety threshold (or if GDI gamma
/// is unavailable on a monitor).
/// </summary>
public sealed class DimmerOverlayService : IDisposable
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    private readonly Dictionary<string, Window> _overlays = new(StringComparer.OrdinalIgnoreCase);

    public event Action? OverlayBroughtToTop;

    public void UpdateOverlay(MonitorInfo monitor, double opacity)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null) return;

        if (!dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(() => UpdateOverlay(monitor, opacity));
            return;
        }

        opacity = System.Math.Clamp(opacity, 0.0, 0.995);

        if (opacity <= 0.005)
        {
            if (_overlays.TryGetValue(monitor.Id, out var existing) && existing.IsVisible)
            {
                existing.Hide();
            }
            return;
        }

        if (!_overlays.TryGetValue(monitor.Id, out var overlay))
        {
            overlay = CreateOverlayWindow();
            _overlays[monitor.Id] = overlay;
        }

        overlay.Opacity = opacity;
        if (!overlay.IsVisible)
        {
            overlay.Show();
        }

        IntPtr hwnd = new WindowInteropHelper(overlay).Handle;
        if (hwnd != IntPtr.Zero)
        {
            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            SetWindowLong(hwnd, GWL_EXSTYLE, exStyle | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
            // Position using exact physical pixel bounds from EnumDisplayMonitors (Per-Monitor DPI safe)
            SetWindowPos(hwnd, HWND_TOPMOST, monitor.Left, monitor.Top, monitor.Width, monitor.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
            OverlayBroughtToTop?.Invoke();
        }
    }

    public void PruneDisconnected(IEnumerable<string> activeMonitorIds)
    {
        var activeSet = new HashSet<string>(activeMonitorIds, StringComparer.OrdinalIgnoreCase);
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted) return;

        void Execute()
        {
            var staleIds = _overlays.Keys.Where(id => !activeSet.Contains(id)).ToList();
            foreach (var id in staleIds)
            {
                if (_overlays.Remove(id, out var win))
                {
                    try { win.Close(); } catch { }
                }
            }
        }

        if (dispatcher.CheckAccess()) Execute();
        else dispatcher.BeginInvoke(Execute);
    }

    public void HideAll()
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null) return;

        void Execute()
        {
            foreach (var win in _overlays.Values)
            {
                if (win.IsVisible) win.Hide();
            }
        }

        if (dispatcher.CheckAccess()) Execute();
        else dispatcher.Invoke(Execute);
    }

    private static Window CreateOverlayWindow()
    {
        var win = new Window
        {
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = System.Windows.Media.Brushes.Black,
            Topmost = true,
            ShowInTaskbar = false,
            ShowActivated = false,
            IsHitTestVisible = false,
            ResizeMode = ResizeMode.NoResize,
            Left = -32000,
            Top = -32000,
            Width = 10,
            Height = 10
        };
        return win;
    }

    public void Dispose()
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        void CloseAll()
        {
            foreach (var win in _overlays.Values)
            {
                try { win.Close(); } catch { }
            }
            _overlays.Clear();
        }

        if (dispatcher is null || dispatcher.HasShutdownStarted) return;
        if (dispatcher.CheckAccess()) CloseAll();
        else dispatcher.Invoke(CloseAll);
    }
}
