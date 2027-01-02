using BrightScreen.Core.Models;
using BrightScreen.Core.Services;

namespace BrightScreen.ViewModels;

public sealed class MonitorViewModel : ObservableObject
{
    private readonly Action<MonitorViewModel, bool> _onChanged;
    private bool _suppressNotification;

    private double _brightness;
    private double _contrast;
    private double _colorTemperatureK;
    private double _gamma;
    private double _redGain;
    private double _greenGain;
    private double _blueGain;
    private double _saturation;
    private ColorFilterMode _filterMode;
    private bool _isSelected;
    private string _controlBadge;

    public MonitorInfo Info { get; }

    public string Id => Info.Id;
    public string FriendlyName => Info.FriendlyName;
    public string ShortName => Info.FriendlyName.Length > 20 ? Info.FriendlyName[..19] + "…" : Info.FriendlyName;
    public string ResolutionText => Info.ResolutionText;
    public bool IsPrimary => Info.IsPrimary;

    public string AnalysisTelemetry => Info.Analysis.TelemetrySummary;
    public string OptimizedRecommendation => Info.Analysis.RecommendationSummary;
    public string PanelClass => Info.Analysis.PanelClass;

    public string ControlBadge
    {
        get => _controlBadge;
        set => SetProperty(ref _controlBadge, value);
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public double Brightness
    {
        get => _brightness;
        set
        {
            double v = System.Math.Clamp(value, MonitorAdjustment.MinBrightness, MonitorAdjustment.MaxBrightness);
            if (System.Math.Abs(_brightness - v) > 0.005)
            {
                _brightness = v;
                OnPropertyChanged();
                OnPropertyChanged(nameof(BrightnessLabel));
                OnPropertyChanged(nameof(IsBlackout));
                OnPropertyChanged(nameof(IsMaxBoost));
                NotifyChanged(isMatrixProperty: false);
            }
        }
    }

    public bool IsBlackout => Brightness <= 0.4;
    public bool IsMaxBoost => Brightness > MonitorAdjustment.NaturalBrightness + 0.4;

    public string BrightnessLabel
    {
        get
        {
            var loc = LocalizationService.Current;
            int rounded = (int)System.Math.Round(Brightness);
            if (rounded == 0) return $"0% · {loc["BrightnessOffTag"]}";
            if (rounded > 100) return $"{rounded}% · {loc["BrightnessMaxTag"]}";
            return $"{rounded}%";
        }
    }

    public double Contrast
    {
        get => _contrast;
        set
        {
            double v = System.Math.Clamp(value, 0.0, 100.0);
            if (System.Math.Abs(_contrast - v) > 0.005)
            {
                _contrast = v;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ContrastLabel));
                NotifyChanged(isMatrixProperty: false);
            }
        }
    }

    public string ContrastLabel => $"{(int)System.Math.Round(Contrast)}%";

    public double ColorTemperatureK
    {
        get => _colorTemperatureK;
        set
        {
            double v = System.Math.Clamp(value, MonitorAdjustment.MinColorTempK, MonitorAdjustment.MaxColorTempK);
            if (System.Math.Abs(_colorTemperatureK - v) > 0.5)
            {
                _colorTemperatureK = v;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ColorTempLabel));
                NotifyChanged(isMatrixProperty: false);
            }
        }
    }

    public string ColorTempLabel
    {
        get
        {
            var loc = LocalizationService.Current;
            int rounded = (int)System.Math.Round(ColorTemperatureK / 10.0) * 10;
            string tag = rounded switch
            {
                < 5200 => loc["Warm"],
                > 7200 => loc["Cool"],
                _ => loc["Neutral"]
            };
            return $"{rounded}K · {tag}";
        }
    }

    public double Gamma
    {
        get => _gamma;
        set
        {
            double v = System.Math.Clamp(value, MonitorAdjustment.MinGamma, MonitorAdjustment.MaxGamma);
            if (System.Math.Abs(_gamma - v) > 0.001)
            {
                _gamma = v;
                OnPropertyChanged();
                OnPropertyChanged(nameof(GammaLabel));
                NotifyChanged(isMatrixProperty: false);
            }
        }
    }

    public string GammaLabel => $"{Gamma:0.00}";

    public double RedGain
    {
        get => _redGain;
        set
        {
            double v = System.Math.Clamp(value, MonitorAdjustment.MinRgbGain, MonitorAdjustment.MaxRgbGain);
            if (System.Math.Abs(_redGain - v) > 0.01)
            {
                _redGain = v;
                OnPropertyChanged();
                OnPropertyChanged(nameof(RedLabel));
                NotifyChanged(isMatrixProperty: false);
            }
        }
    }

    public string RedLabel => $"{(int)System.Math.Round(RedGain)}%";

    public double GreenGain
    {
        get => _greenGain;
        set
        {
            double v = System.Math.Clamp(value, MonitorAdjustment.MinRgbGain, MonitorAdjustment.MaxRgbGain);
            if (System.Math.Abs(_greenGain - v) > 0.01)
            {
                _greenGain = v;
                OnPropertyChanged();
                OnPropertyChanged(nameof(GreenLabel));
                NotifyChanged(isMatrixProperty: false);
            }
        }
    }

    public string GreenLabel => $"{(int)System.Math.Round(GreenGain)}%";

    public double BlueGain
    {
        get => _blueGain;
        set
        {
            double v = System.Math.Clamp(value, MonitorAdjustment.MinRgbGain, MonitorAdjustment.MaxRgbGain);
            if (System.Math.Abs(_blueGain - v) > 0.01)
            {
                _blueGain = v;
                OnPropertyChanged();
                OnPropertyChanged(nameof(BlueLabel));
                NotifyChanged(isMatrixProperty: false);
            }
        }
    }

    public string BlueLabel => $"{(int)System.Math.Round(BlueGain)}%";

    public double Saturation
    {
        get => _saturation;
        set
        {
            double v = System.Math.Clamp(value, MonitorAdjustment.MinSaturation, MonitorAdjustment.MaxSaturation);
            if (System.Math.Abs(_saturation - v) > 0.01)
            {
                _saturation = v;
                OnPropertyChanged();
                OnPropertyChanged(nameof(SaturationLabel));
                NotifyChanged(isMatrixProperty: true);
            }
        }
    }

    public string SaturationLabel => $"{(int)System.Math.Round(Saturation)}%";

    public ColorFilterMode FilterMode
    {
        get => _filterMode;
        set
        {
            if (SetProperty(ref _filterMode, value))
            {
                OnPropertyChanged(nameof(IsFilterNormal));
                OnPropertyChanged(nameof(IsFilterGrayscale));
                OnPropertyChanged(nameof(IsFilterSepia));
                OnPropertyChanged(nameof(IsFilterInvert));
                NotifyChanged(isMatrixProperty: true);
            }
        }
    }

    public bool IsFilterNormal => FilterMode == ColorFilterMode.Normal;
    public bool IsFilterGrayscale => FilterMode == ColorFilterMode.Grayscale;
    public bool IsFilterSepia => FilterMode == ColorFilterMode.Sepia;
    public bool IsFilterInvert => FilterMode == ColorFilterMode.Invert;

    public MonitorViewModel(MonitorInfo info, MonitorAdjustment initial, string initialBadge, Action<MonitorViewModel, bool> onChanged)
    {
        Info = info;
        _controlBadge = initialBadge;
        _onChanged = onChanged;
        LoadFromAdjustment(initial);
    }

    public void LoadFromAdjustment(MonitorAdjustment adjustment)
    {
        _suppressNotification = true;
        try
        {
            Brightness = adjustment.Brightness;
            Contrast = adjustment.Contrast;
            ColorTemperatureK = adjustment.ColorTemperatureK;
            Gamma = adjustment.Gamma;
            RedGain = adjustment.RedGain;
            GreenGain = adjustment.GreenGain;
            BlueGain = adjustment.BlueGain;
            Saturation = adjustment.Saturation;
            FilterMode = adjustment.FilterMode;
        }
        finally
        {
            _suppressNotification = false;
        }
    }

    public void SyncMatrixPropertiesSilently(double saturation, ColorFilterMode filter)
    {
        _suppressNotification = true;
        try
        {
            Saturation = saturation;
            FilterMode = filter;
        }
        finally
        {
            _suppressNotification = false;
        }
    }

    public MonitorAdjustment ToAdjustment() => new()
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

    public void RefreshLocalizedLabels()
    {
        OnPropertyChanged(nameof(BrightnessLabel));
        OnPropertyChanged(nameof(ColorTempLabel));
    }

    private void NotifyChanged(bool isMatrixProperty)
    {
        if (!_suppressNotification)
        {
            _onChanged(this, isMatrixProperty);
        }
    }
}
