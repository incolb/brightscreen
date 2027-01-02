using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using BrightScreen.Core.Models;
using BrightScreen.Core.Services;

namespace BrightScreen.Services;

public sealed class TrayIconService : IDisposable
{
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private Icon? _generatedIcon;

    public event Action? ToggleFlyoutRequested;
    public event Action<string>? ApplyPresetRequested;
    public event Action? RefreshMonitorsRequested;
    public event Action? ResetAllRequested;
    public event Action? OpenSettingsRequested;
    public event Action? ExitRequested;

    public TrayIconService(AppIconVariant initialVariant = AppIconVariant.WarmSun)
    {
        _menu = new ContextMenuStrip
        {
            ShowImageMargin = false
        };

        _generatedIcon = AppIconService.CreateDrawingIcon(initialVariant);
        _notifyIcon = new NotifyIcon
        {
            Icon = _generatedIcon,
            Text = "BrightScreen — Ekran boshqaruvi",
            Visible = true,
            ContextMenuStrip = _menu
        };

        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                ToggleFlyoutRequested?.Invoke();
            }
        };
    }

    public void UpdateIcon(AppIconVariant variant)
    {
        var next = AppIconService.CreateDrawingIcon(variant);
        var prev = _generatedIcon;
        _generatedIcon = next;
        _notifyIcon.Icon = next;
        prev?.Dispose();
    }

    public void RebuildMenu(IEnumerable<ColorPreset> presets)
    {
        var loc = LocalizationService.Current;
        _notifyIcon.Text = $"{loc["AppTitle"]} — {loc["Subtitle"]}";

        _menu.Items.Clear();

        var openItem = new ToolStripMenuItem(loc["Tray_Open"]) { Font = new Font(_menu.Font, FontStyle.Bold) };
        openItem.Click += (_, _) => ToggleFlyoutRequested?.Invoke();
        _menu.Items.Add(openItem);

        _menu.Items.Add(new ToolStripSeparator());

        var presetsMenu = new ToolStripMenuItem(loc["Tray_Presets"]);
        foreach (var preset in presets)
        {
            string label = !string.IsNullOrEmpty(preset.LocalizationKey)
                ? loc[preset.LocalizationKey]
                : preset.Name;
            var item = new ToolStripMenuItem($"{preset.Icon}  {label}");
            string id = preset.Id;
            item.Click += (_, _) => ApplyPresetRequested?.Invoke(id);
            presetsMenu.DropDownItems.Add(item);
        }
        _menu.Items.Add(presetsMenu);

        var refreshItem = new ToolStripMenuItem(loc["Tray_Refresh"]);
        refreshItem.Click += (_, _) => RefreshMonitorsRequested?.Invoke();
        _menu.Items.Add(refreshItem);

        var resetItem = new ToolStripMenuItem(loc["Tray_ResetAll"]);
        resetItem.Click += (_, _) => ResetAllRequested?.Invoke();
        _menu.Items.Add(resetItem);

        _menu.Items.Add(new ToolStripSeparator());

        var settingsItem = new ToolStripMenuItem(loc["Tray_Settings"]);
        settingsItem.Click += (_, _) => OpenSettingsRequested?.Invoke();
        _menu.Items.Add(settingsItem);

        var exitItem = new ToolStripMenuItem(loc["Tray_Exit"]);
        exitItem.Click += (_, _) => ExitRequested?.Invoke();
        _menu.Items.Add(exitItem);
    }

    public static Icon CreateCrispSunIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        // Soft glowing dark backdrop circle for contrast on both light & dark taskbars
        using (var bgBrush = new SolidBrush(Color.FromArgb(235, 22, 27, 38)))
        {
            g.FillEllipse(bgBrush, 1, 1, 30, 30);
        }

        // Subtle outer border ring
        using (var ringPen = new Pen(Color.FromArgb(200, 255, 196, 77), 1.6f))
        {
            g.DrawEllipse(ringPen, 2, 2, 28, 28);
        }

        // Crisp sun rays
        using (var rayPen = new Pen(Color.FromArgb(255, 255, 206, 86), 2.1f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            float cx = 16f, cy = 16f;
            for (int i = 0; i < 8; i++)
            {
                double angle = i * System.Math.PI / 4.0;
                float x1 = cx + (float)(System.Math.Cos(angle) * 7.6);
                float y1 = cy + (float)(System.Math.Sin(angle) * 7.6);
                float x2 = cx + (float)(System.Math.Cos(angle) * 11.2);
                float y2 = cy + (float)(System.Math.Sin(angle) * 11.2);
                g.DrawLine(rayPen, x1, y1, x2, y2);
            }
        }

        // Half-shaded sun core (symbolizing brightness + contrast)
        using (var sunBrush = new SolidBrush(Color.FromArgb(255, 255, 214, 102)))
        {
            g.FillEllipse(sunBrush, 10.5f, 10.5f, 11f, 11f);
        }
        using (var halfBrush = new SolidBrush(Color.FromArgb(255, 255, 152, 54)))
        {
            g.FillPie(halfBrush, 10.5f, 10.5f, 11f, 11f, -90, 180);
        }

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            return (Icon)Icon.FromHandle(hIcon).Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _generatedIcon?.Dispose();
    }
}
