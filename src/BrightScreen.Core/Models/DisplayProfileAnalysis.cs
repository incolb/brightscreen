namespace BrightScreen.Core.Models;

/// <summary>
/// Hardware telemetry and synthesized optimal visual calibration profile for a single monitor,
/// derived from real EDID binary descriptors, DisplayConfig output technology, refresh rate,
/// and hardware control capabilities.
/// </summary>
public sealed class DisplayProfileAnalysis
{
    public bool HasEdidData { get; set; }
    public double WidthCm { get; set; }
    public double HeightCm { get; set; }
    public double DiagonalInches { get; set; }
    public double Ppi { get; set; }
    public double NativeGamma { get; set; } = 2.20;
    public double SrgbGamutCoveragePercent { get; set; } = 98.0;
    public int NativeWhitePointK { get; set; } = 6500;
    public int RefreshRateHz { get; set; } = 60;
    public string ConnectionLabel { get; set; } = "Display";
    public string PanelClass { get; set; } = "Standard";
    public string RecommendationSummary { get; set; } = string.Empty;

    public MonitorAdjustment OptimizedAdjustment { get; set; } = MonitorAdjustment.CreateNeutral();

    public string TelemetrySummary
    {
        get
        {
            var parts = new List<string>();
            if (DiagonalInches >= 5.0) parts.Add($"{DiagonalInches:0.0}\"");
            if (RefreshRateHz > 0) parts.Add($"{RefreshRateHz}Hz");
            if (HasEdidData)
            {
                parts.Add($"γ{NativeGamma:0.00}");
                if (SrgbGamutCoveragePercent >= 40)
                {
                    parts.Add($"{System.Math.Round(SrgbGamutCoveragePercent)}% sRGB");
                }
            }
            if (!string.IsNullOrWhiteSpace(ConnectionLabel)) parts.Add(ConnectionLabel);
            return string.Join(" · ", parts);
        }
    }
}
