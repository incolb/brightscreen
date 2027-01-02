using System.Windows;
using BrightScreen.Core.Models;

namespace BrightScreen.Services;

/// <summary>
/// Dynamically swaps between Default and Monochrome-Glass UI palettes in Dark and Light modes
/// without restarting the application.
/// </summary>
public static class ThemeManager
{
    private static ResourceDictionary? _currentPalette;

    public static void ApplyTheme(UiStyle style, ThemeMode mode)
    {
        var app = System.Windows.Application.Current;
        if (app is null) return;

        string uriString = (style, mode) switch
        {
            (UiStyle.MonochromeGlass, ThemeMode.Dark) => "Themes/PaletteMonochromeGlassDark.xaml",
            (UiStyle.MonochromeGlass, ThemeMode.Light) => "Themes/PaletteMonochromeGlassLight.xaml",
            (UiStyle.Default, ThemeMode.Light) => "Themes/PaletteDefaultLight.xaml",
            _ => "Themes/PaletteDefaultDark.xaml"
        };

        var newPalette = new ResourceDictionary
        {
            Source = new Uri(uriString, UriKind.Relative)
        };

        var merged = app.Resources.MergedDictionaries;
        if (_currentPalette is not null)
        {
            merged.Remove(_currentPalette);
        }

        // Insert palette at index 0 so SharedControls DynamicResources always resolve against it
        merged.Insert(0, newPalette);
        _currentPalette = newPalette;
    }
}
