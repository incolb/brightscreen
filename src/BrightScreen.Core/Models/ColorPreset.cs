namespace BrightScreen.Core.Models;

public sealed class ColorPreset
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string LocalizationKey { get; set; } = string.Empty;
    public string Icon { get; set; } = "☀";
    public bool IsBuiltIn { get; set; }

    public int Brightness { get; set; } = 80;
    public int Contrast { get; set; } = 50;
    public int ColorTemperatureK { get; set; } = 6500;
    public double Gamma { get; set; } = 1.0;
    public int RedGain { get; set; } = 100;
    public int GreenGain { get; set; } = 100;
    public int BlueGain { get; set; } = 100;
    public int Saturation { get; set; } = 100;
    public ColorFilterMode FilterMode { get; set; } = ColorFilterMode.Normal;

    public MonitorAdjustment ToAdjustment()
    {
        var adj = new MonitorAdjustment
        {
            Brightness = Brightness,
            Contrast = Contrast,
            ColorTemperatureK = ColorTemperatureK,
            Gamma = Gamma,
            RedGain = RedGain,
            GreenGain = GreenGain,
            BlueGain = BlueGain,
            Saturation = Saturation,
            FilterMode = FilterMode
        };
        adj.Clamp();
        return adj;
    }

    public static ColorPreset FromAdjustment(string id, string name, MonitorAdjustment adjustment, string icon = "★")
    {
        return new ColorPreset
        {
            Id = id,
            Name = name,
            Icon = icon,
            IsBuiltIn = false,
            Brightness = (int)System.Math.Round(adjustment.Brightness),
            Contrast = (int)System.Math.Round(adjustment.Contrast),
            ColorTemperatureK = (int)System.Math.Round(adjustment.ColorTemperatureK),
            Gamma = System.Math.Round(adjustment.Gamma, 2),
            RedGain = (int)System.Math.Round(adjustment.RedGain),
            GreenGain = (int)System.Math.Round(adjustment.GreenGain),
            BlueGain = (int)System.Math.Round(adjustment.BlueGain),
            Saturation = (int)System.Math.Round(adjustment.Saturation),
            FilterMode = adjustment.FilterMode
        };
    }
}
