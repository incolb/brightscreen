namespace BrightScreen.Core.Models;

public enum ControlMode
{
    Auto = 0,
    HardwareOnly = 1,
    SoftwareOnly = 2,
    HybridBoth = 3
}

public enum MonitorControlOverride
{
    Auto = 0,
    Software = 1,
    Hardware = 2,
    HybridBoth = 3
}

public enum ColorFilterMode
{
    Normal = 0,
    Grayscale = 1,
    Sepia = 2,
    Invert = 3
}

public enum UiStyle
{
    Default = 0,
    MonochromeGlass = 1
}

public enum ThemeMode
{
    Dark = 0,
    Light = 1
}

public enum AppIconVariant
{
    WarmSun = 0,
    MonochromeGlass = 1
}

/// <summary>
/// Full continuous double-precision display parameters enabling sub-percent, butter-smooth
/// 16-bit GPU LUT transitions at 60–144Hz without discrete integer stepping.
/// Backwards-compatible with existing JSON integer values.
/// </summary>
public sealed class MonitorAdjustment
{
    public const double MinBrightness = 0.0;       // True pitch-black blackout (0%)
    public const double NaturalBrightness = 100.0; // Full native 100% brightness
    public const double MaxBrightness = 130.0;     // Maximum Overdrive Luminance Boost (130%)

    public const double MinContrast = 0.0;
    public const double MaxContrast = 100.0;
    public const double MinColorTempK = 1900.0;
    public const double MaxColorTempK = 10000.0;
    public const double NeutralColorTempK = 6500.0;
    public const double MinGamma = 0.50;
    public const double MaxGamma = 2.20;
    public const double MinRgbGain = 20.0;
    public const double MaxRgbGain = 100.0;
    public const double MinSaturation = 0.0;
    public const double MaxSaturation = 150.0;

    public double Brightness { get; set; } = NaturalBrightness;
    public double Contrast { get; set; } = 50.0;
    public double ColorTemperatureK { get; set; } = NeutralColorTempK;
    public double Gamma { get; set; } = 1.0;
    public double RedGain { get; set; } = 100.0;
    public double GreenGain { get; set; } = 100.0;
    public double BlueGain { get; set; } = 100.0;
    public double Saturation { get; set; } = 100.0;
    public ColorFilterMode FilterMode { get; set; } = ColorFilterMode.Normal;

    public MonitorAdjustment Clone() => new()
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

    public void Clamp()
    {
        Brightness = System.Math.Clamp(Sanitize(Brightness, NaturalBrightness), MinBrightness, MaxBrightness);
        Contrast = System.Math.Clamp(Sanitize(Contrast, 50.0), MinContrast, MaxContrast);
        ColorTemperatureK = System.Math.Clamp(Sanitize(ColorTemperatureK, NeutralColorTempK), MinColorTempK, MaxColorTempK);
        Gamma = System.Math.Clamp(Sanitize(Gamma, 1.0), MinGamma, MaxGamma);
        RedGain = System.Math.Clamp(Sanitize(RedGain, 100.0), MinRgbGain, MaxRgbGain);
        GreenGain = System.Math.Clamp(Sanitize(GreenGain, 100.0), MinRgbGain, MaxRgbGain);
        BlueGain = System.Math.Clamp(Sanitize(BlueGain, 100.0), MinRgbGain, MaxRgbGain);
        Saturation = System.Math.Clamp(Sanitize(Saturation, 100.0), MinSaturation, MaxSaturation);
    }

    public static MonitorAdjustment Lerp(MonitorAdjustment from, MonitorAdjustment to, double t)
    {
        t = System.Math.Clamp(t, 0.0, 1.0);
        return new MonitorAdjustment
        {
            Brightness = from.Brightness + (to.Brightness - from.Brightness) * t,
            Contrast = from.Contrast + (to.Contrast - from.Contrast) * t,
            ColorTemperatureK = from.ColorTemperatureK + (to.ColorTemperatureK - from.ColorTemperatureK) * t,
            Gamma = from.Gamma + (to.Gamma - from.Gamma) * t,
            RedGain = from.RedGain + (to.RedGain - from.RedGain) * t,
            GreenGain = from.GreenGain + (to.GreenGain - from.GreenGain) * t,
            BlueGain = from.BlueGain + (to.BlueGain - from.BlueGain) * t,
            Saturation = from.Saturation + (to.Saturation - from.Saturation) * t,
            FilterMode = t >= 0.5 ? to.FilterMode : from.FilterMode
        };
    }

    public bool IsCloseTo(MonitorAdjustment other)
    {
        return System.Math.Abs(Brightness - other.Brightness) < 0.05
            && System.Math.Abs(Contrast - other.Contrast) < 0.05
            && System.Math.Abs(ColorTemperatureK - other.ColorTemperatureK) < 2.0
            && System.Math.Abs(Gamma - other.Gamma) < 0.002
            && System.Math.Abs(RedGain - other.RedGain) < 0.05
            && System.Math.Abs(GreenGain - other.GreenGain) < 0.05
            && System.Math.Abs(BlueGain - other.BlueGain) < 0.05
            && System.Math.Abs(Saturation - other.Saturation) < 0.05
            && FilterMode == other.FilterMode;
    }

    public static MonitorAdjustment CreateNeutral(double brightness = NaturalBrightness, double contrast = 50.0)
    {
        var adj = new MonitorAdjustment
        {
            Brightness = brightness,
            Contrast = contrast,
            ColorTemperatureK = NeutralColorTempK,
            Gamma = 1.0,
            RedGain = 100.0,
            GreenGain = 100.0,
            BlueGain = 100.0,
            Saturation = 100.0,
            FilterMode = ColorFilterMode.Normal
        };
        adj.Clamp();
        return adj;
    }

    public bool HasSoftwareColorAdjustments(bool contrastHandledByHardwareOnly, bool brightnessHandledByHardwareOnly)
    {
        if (Brightness > NaturalBrightness + 0.01) return true;
        if (!brightnessHandledByHardwareOnly && Brightness < NaturalBrightness - 0.01) return true;
        if (!contrastHandledByHardwareOnly && System.Math.Abs(Contrast - 50.0) > 0.01) return true;
        if (System.Math.Abs(ColorTemperatureK - NeutralColorTempK) > 1.0) return true;
        if (System.Math.Abs(Gamma - 1.0) > 0.003) return true;
        if (RedGain < 99.99 || GreenGain < 99.99 || BlueGain < 99.99) return true;
        return false;
    }

    public bool HasMatrixEffects()
    {
        return System.Math.Abs(Saturation - 100.0) > 0.05 || FilterMode != ColorFilterMode.Normal;
    }

    private static double Sanitize(double v, double fallback)
        => double.IsNaN(v) || double.IsInfinity(v) ? fallback : v;
}
