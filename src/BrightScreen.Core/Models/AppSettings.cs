namespace BrightScreen.Core.Models;

public sealed class AppSettings
{
    public int SettingsSchemaVersion { get; set; } = 1;
    public string Language { get; set; } = "uz";
    public UiStyle UiStyle { get; set; } = UiStyle.Default;
    public ThemeMode ThemeMode { get; set; } = ThemeMode.Dark;
    public AppIconVariant AppIcon { get; set; } = AppIconVariant.WarmSun;
    public bool ShowInTaskbar { get; set; } = true;
    public bool MinimizeToTrayOnClose { get; set; } = true;
    public bool AutoUpdateEnabled { get; set; } = true;

    public ControlMode ControlMode { get; set; } = ControlMode.Auto;
    public bool SyncAllMonitors { get; set; }
    public bool StartWithWindows { get; set; }
    public bool ResetSoftwareOnExit { get; set; } = true;
    public bool ShowOsdOnHotkey { get; set; } = true;
    public bool HotkeysEnabled { get; set; } = true;
    public int HotkeyStep { get; set; } = 5;
    public uint ResetHotkeyModifiers { get; set; } = Services.HotkeyFormatting.DefaultResetModifiers;
    public uint ResetHotkeyVirtualKey { get; set; } = Services.HotkeyFormatting.DefaultResetVirtualKey;

    public bool ScheduleEnabled { get; set; }
    public int DayStartHour { get; set; } = 7;
    public int DayStartMinute { get; set; } = 0;
    public int NightStartHour { get; set; } = 21;
    public int NightStartMinute { get; set; } = 0;
    public int ScheduleTransitionMinutes { get; set; } = 30;

    public int DayBrightness { get; set; } = 100;
    public int DayContrast { get; set; } = 50;
    public int DayColorTemperatureK { get; set; } = 6500;

    public int NightBrightness { get; set; } = 35;
    public int NightContrast { get; set; } = 45;
    public int NightColorTemperatureK { get; set; } = 3400;

    public string ActivePresetId { get; set; } = string.Empty;
    public List<ColorPreset> CustomPresets { get; set; } = new();
    public Dictionary<string, MonitorAdjustment> SavedMonitorAdjustments { get; set; } = new();
    public Dictionary<string, MonitorControlOverride> MonitorControlOverrides { get; set; } = new();
}
