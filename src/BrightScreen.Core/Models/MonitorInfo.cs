using System.Text.Json.Serialization;

namespace BrightScreen.Core.Models;

public sealed class MonitorInfo
{
    public string Id { get; set; } = string.Empty;
    public string DeviceName { get; set; } = string.Empty;
    public string FriendlyName { get; set; } = string.Empty;
    public int Index { get; set; }
    public bool IsPrimary { get; set; }
    public bool IsInternal { get; set; }
    public bool IsHdrActive { get; set; }
    public uint OutputTechnology { get; set; }

    public int Left { get; set; }
    public int Top { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }

    public bool SupportsWmiBrightness { get; set; }
    public bool SupportsDdcBrightness { get; set; }
    public bool DdcBrightnessVerified { get; set; }
    public bool SupportsDdcContrast { get; set; }
    public bool DdcContrastVerified { get; set; }
    public bool SupportsGammaRamp { get; set; }

    public uint DdcBrightnessMin { get; set; }
    public uint DdcBrightnessMax { get; set; } = 100;
    public int InitialHardwareBrightness { get; set; } = 100;

    public uint DdcContrastMin { get; set; }
    public uint DdcContrastMax { get; set; } = 100;
    public int InitialHardwareContrast { get; set; } = 50;

    [JsonIgnore]
    public IntPtr HMonitor { get; set; }

    [JsonIgnore]
    public string WmiInstanceName { get; set; } = string.Empty;

    [JsonIgnore]
    public DisplayProfileAnalysis Analysis { get; set; } = new();

    [JsonIgnore]
    public bool HasReliableHardwareBrightness => SupportsWmiBrightness || DdcBrightnessVerified;

    [JsonIgnore]
    public bool HasReliableHardwareContrast => DdcContrastVerified;

    [JsonIgnore]
    public bool HasAnyHardwareBrightness => SupportsWmiBrightness || SupportsDdcBrightness;

    [JsonIgnore]
    public bool HasAnyHardwareContrast => SupportsDdcContrast;

    [JsonIgnore]
    public string ResolutionText => $"{Width}×{Height}";

    [JsonIgnore]
    public string ControlBadge
    {
        get
        {
            if (SupportsWmiBrightness) return "WMI + GPU";
            if (DdcBrightnessVerified && DdcContrastVerified) return "DDC/CI";
            if (DdcBrightnessVerified) return "DDC + GPU";
            return "GPU LUT";
        }
    }
}
