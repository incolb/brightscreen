using BrightScreen.Core.Models;

namespace BrightScreen.Core.Services;

public static class PresetLibrary
{
    public const string PresetOptimized = "builtin_optimized";
    public const string PresetStandard = "builtin_standard";
    public const string PresetNight = "builtin_night";
    public const string PresetReading = "builtin_reading";
    public const string PresetMovie = "builtin_movie";
    public const string PresetGaming = "builtin_gaming";
    public const string PresetDesign = "builtin_design";

    public static IReadOnlyList<ColorPreset> GetBuiltInPresets() =>
    [
        new ColorPreset
        {
            Id = PresetOptimized,
            LocalizationKey = "Preset_Optimized",
            Name = "Optimized",
            Icon = "✦",
            IsBuiltIn = true,
            Brightness = 92,
            Contrast = 55,
            ColorTemperatureK = 6400,
            Gamma = 1.00,
            RedGain = 100,
            GreenGain = 100,
            BlueGain = 100,
            Saturation = 106,
            FilterMode = ColorFilterMode.Normal
        },
        new ColorPreset
        {
            Id = PresetStandard,
            LocalizationKey = "Preset_Standard",
            Name = "Standart",
            Icon = "☀",
            IsBuiltIn = true,
            Brightness = 100,
            Contrast = 50,
            ColorTemperatureK = 6500,
            Gamma = 1.00,
            RedGain = 100,
            GreenGain = 100,
            BlueGain = 100,
            Saturation = 100,
            FilterMode = ColorFilterMode.Normal
        },
        new ColorPreset
        {
            Id = PresetNight,
            LocalizationKey = "Preset_Night",
            Name = "Tun",
            Icon = "☾",
            IsBuiltIn = true,
            Brightness = 35,
            Contrast = 45,
            ColorTemperatureK = 3400,
            Gamma = 0.95,
            RedGain = 100,
            GreenGain = 96,
            BlueGain = 88,
            Saturation = 92,
            FilterMode = ColorFilterMode.Normal
        },
        new ColorPreset
        {
            Id = PresetReading,
            LocalizationKey = "Preset_Reading",
            Name = "O'qish",
            Icon = "📖",
            IsBuiltIn = true,
            Brightness = 60,
            Contrast = 46,
            ColorTemperatureK = 4600,
            Gamma = 1.02,
            RedGain = 100,
            GreenGain = 98,
            BlueGain = 92,
            Saturation = 85,
            FilterMode = ColorFilterMode.Normal
        },
        new ColorPreset
        {
            Id = PresetMovie,
            LocalizationKey = "Preset_Movie",
            Name = "Kino",
            Icon = "🎬",
            IsBuiltIn = true,
            Brightness = 75,
            Contrast = 62,
            ColorTemperatureK = 6200,
            Gamma = 1.08,
            RedGain = 100,
            GreenGain = 100,
            BlueGain = 100,
            Saturation = 114,
            FilterMode = ColorFilterMode.Normal
        },
        new ColorPreset
        {
            Id = PresetGaming,
            LocalizationKey = "Preset_Gaming",
            Name = "O'yin",
            Icon = "🎮",
            IsBuiltIn = true,
            Brightness = 90,
            Contrast = 68,
            ColorTemperatureK = 6900,
            Gamma = 1.12,
            RedGain = 100,
            GreenGain = 100,
            BlueGain = 100,
            Saturation = 122,
            FilterMode = ColorFilterMode.Normal
        },
        new ColorPreset
        {
            Id = PresetDesign,
            LocalizationKey = "Preset_Design",
            Name = "Dizayn",
            Icon = "🎨",
            IsBuiltIn = true,
            Brightness = 85,
            Contrast = 50,
            ColorTemperatureK = 6500,
            Gamma = 1.00,
            RedGain = 100,
            GreenGain = 100,
            BlueGain = 100,
            Saturation = 100,
            FilterMode = ColorFilterMode.Normal
        }
    ];

    public static List<ColorPreset> GetAllPresets(IEnumerable<ColorPreset>? customPresets)
    {
        var all = new List<ColorPreset>(GetBuiltInPresets());
        if (customPresets is not null)
        {
            all.AddRange(customPresets);
        }
        return all;
    }
}
