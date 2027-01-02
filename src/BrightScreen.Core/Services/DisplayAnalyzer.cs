using Microsoft.Win32;
using BrightScreen.Core.Models;
using BrightScreen.Core.Native;

namespace BrightScreen.Core.Services;

/// <summary>
/// Analyzes each connected monitor's real EDID binary block (physical panel dimensions,
/// native gamma, 10-bit CIE chromaticity primaries, sRGB gamut coverage, white point Kelvin),
/// refresh rate, connector type, and hardware brightness/contrast capabilities to synthesize
/// a custom per-display "Optimized" calibration preset.
/// </summary>
public static class DisplayAnalyzer
{
    private const double SrgbTriangleArea = 0.11205; // R(0.64,0.33), G(0.30,0.60), B(0.15,0.06)

    public static DisplayProfileAnalysis AnalyzeMonitor(MonitorInfo monitor)
    {
        byte[]? edid = ReadEdidBytesFromRegistry(monitor.Id);
        int refreshHz = Win32DisplayApi.QueryRefreshRateHz(monitor.DeviceName);
        string connection = FormatConnectionTechnology(monitor.OutputTechnology, monitor.IsInternal);

        return AnalyzeFromTelemetry(monitor, edid, refreshHz, connection);
    }

    public static DisplayProfileAnalysis AnalyzeFromTelemetry(
        MonitorInfo monitor,
        byte[]? edidBytes,
        int refreshHz,
        string connectionLabel)
    {
        var analysis = new DisplayProfileAnalysis
        {
            RefreshRateHz = refreshHz > 0 ? refreshHz : 60,
            ConnectionLabel = connectionLabel
        };

        if (edidBytes is { Length: >= 128 } && IsValidEdidHeader(edidBytes))
        {
            analysis.HasEdidData = true;
            ParseEdidMetrics(edidBytes, monitor.Width, monitor.Height, analysis);
        }
        else
        {
            analysis.NativeGamma = 2.20;
            analysis.SrgbGamutCoveragePercent = monitor.Width >= 1920 ? 96.0 : 84.0;
            analysis.NativeWhitePointK = 6500;
        }

        analysis.PanelClass = ClassifyPanel(monitor, analysis);
        analysis.OptimizedAdjustment = ComputeOptimizedAdjustment(monitor, analysis);
        analysis.RecommendationSummary = BuildRecommendationSummary(analysis);
        return analysis;
    }

    private static bool IsValidEdidHeader(byte[] edid)
    {
        return edid[0] == 0x00 && edid[1] == 0xFF && edid[2] == 0xFF && edid[3] == 0xFF
            && edid[4] == 0xFF && edid[5] == 0xFF && edid[6] == 0xFF && edid[7] == 0x00;
    }

    private static void ParseEdidMetrics(byte[] edid, int widthPx, int heightPx, DisplayProfileAnalysis analysis)
    {
        // Bytes 21-22: Max Horizontal/Vertical image size in cm
        double wCm = edid[21];
        double hCm = edid[22];

        // Refine using Detailed Timing Descriptor (bytes 54..71) if available (mm precision!)
        if (edid[54] != 0 || edid[55] != 0)
        {
            int wMm = edid[66] | ((edid[68] & 0xF0) << 4);
            int hMm = edid[67] | ((edid[68] & 0x0F) << 8);
            if (wMm is >= 100 and <= 2500 && hMm is >= 80 and <= 1500)
            {
                wCm = wMm / 10.0;
                hCm = hMm / 10.0;
            }
        }

        if (wCm > 5 && hCm > 5)
        {
            analysis.WidthCm = System.Math.Round(wCm, 1);
            analysis.HeightCm = System.Math.Round(hCm, 1);
            double diagCm = System.Math.Sqrt(wCm * wCm + hCm * hCm);
            analysis.DiagonalInches = System.Math.Round(diagCm / 2.54, 1);
            if (widthPx > 0 && heightPx > 0 && analysis.DiagonalInches > 1.0)
            {
                double diagPx = System.Math.Sqrt((double)widthPx * widthPx + (double)heightPx * heightPx);
                analysis.Ppi = System.Math.Round(diagPx / analysis.DiagonalInches, 0);
            }
        }

        // Byte 23: Native panel gamma = (value + 100) / 100.0 (0xFF means stored in extension block)
        if (edid[23] is >= 50 and <= 220)
        {
            analysis.NativeGamma = System.Math.Round((edid[23] + 100) / 100.0, 2);
        }
        else
        {
            analysis.NativeGamma = 2.20;
        }

        // Bytes 25..34: 10-bit CIE 1931 chromaticity coordinates (R, G, B, White)
        double rx = ((edid[27] << 2) | ((edid[25] >> 6) & 0x03)) / 1024.0;
        double ry = ((edid[28] << 2) | ((edid[25] >> 4) & 0x03)) / 1024.0;
        double gx = ((edid[29] << 2) | ((edid[25] >> 2) & 0x03)) / 1024.0;
        double gy = ((edid[30] << 2) | (edid[25] & 0x03)) / 1024.0;
        double bx = ((edid[31] << 2) | ((edid[26] >> 6) & 0x03)) / 1024.0;
        double by = ((edid[32] << 2) | ((edid[26] >> 4) & 0x03)) / 1024.0;
        double wx = ((edid[33] << 2) | ((edid[26] >> 2) & 0x03)) / 1024.0;
        double wy = ((edid[34] << 2) | (edid[26] & 0x03)) / 1024.0;

        // Triangle area in CIE 1931 xy space compared against sRGB reference triangle
        double area = 0.5 * System.Math.Abs(rx * (gy - by) + gx * (by - ry) + bx * (ry - gy));
        if (area is >= 0.04 and <= 0.22)
        {
            analysis.SrgbGamutCoveragePercent = System.Math.Round(System.Math.Clamp((area / SrgbTriangleArea) * 100.0, 50.0, 155.0), 1);
        }
        else
        {
            analysis.SrgbGamutCoveragePercent = 96.0;
        }

        // McCamy's CCT formula from EDID white point (wx, wy)
        if (wx is >= 0.25 and <= 0.42 && wy is >= 0.25 and <= 0.42)
        {
            double denom = 0.1858 - wy;
            if (System.Math.Abs(denom) > 0.001)
            {
                double n = (wx - 0.3320) / denom;
                double cct = 449.0 * n * n * n + 3525.0 * n * n + 6823.3 * n + 5520.33;
                if (cct is >= 3500 and <= 12000)
                {
                    analysis.NativeWhitePointK = (int)System.Math.Round(cct / 50.0) * 50;
                }
            }
        }
    }

    private static string ClassifyPanel(MonitorInfo monitor, DisplayProfileAnalysis a)
    {
        if (monitor.IsInternal) return "Laptop Panel";
        if (a.SrgbGamutCoveragePercent >= 112) return "Wide-Gamut Display";
        if (a.RefreshRateHz >= 100) return "High-Refresh Display";
        if (monitor.Width >= 2560) return "HiDPI Display";
        if (monitor.Width <= 1366) return "Compact Display";
        return "Standard Desktop";
    }

    private static MonitorAdjustment ComputeOptimizedAdjustment(MonitorInfo monitor, DisplayProfileAnalysis a)
    {
        // 1. Gamma Calibration: compensate native EDID gamma toward perceptual reference 2.20
        // Since V_out = V_in^(1/gammaSlider) and panel outputs V_out^nativeGamma,
        // exact 2.20 target requires gammaSlider = nativeGamma / 2.20 (bounded conservatively).
        double targetGamma = System.Math.Round(System.Math.Clamp(a.NativeGamma / 2.20, 0.84, 1.18), 2);
        if (System.Math.Abs(targetGamma - 1.0) < 0.02) targetGamma = 1.00;

        // 2. White-point Calibration: gently neutralize overly blue (>6900K) or overly yellow (<6100K) factory white points
        int targetTempK = 6400;
        if (a.NativeWhitePointK > 6900)
        {
            int shift = (int)System.Math.Min(700, (a.NativeWhitePointK - 6500) * 0.45);
            targetTempK = 6500 - shift;
        }
        else if (a.NativeWhitePointK < 6100)
        {
            int shift = (int)System.Math.Min(500, (6500 - a.NativeWhitePointK) * 0.45);
            targetTempK = 6500 + shift;
        }
        targetTempK = (int)System.Math.Round(targetTempK / 50.0) * 50;

        // 3. Gamut-aware Saturation & Contrast tuning
        int targetSaturation;
        int targetContrast;
        if (a.SrgbGamutCoveragePercent < 86.0)
        {
            // Narrow-gamut / budget / secondary panel: lift vibrancy & crispness
            targetSaturation = 114;
            targetContrast = 58;
        }
        else if (a.SrgbGamutCoveragePercent > 112.0)
        {
            // Wide-gamut panel (DCI-P3 / AdobeRGB): keep colors natural & controlled
            targetSaturation = 96;
            targetContrast = 52;
        }
        else
        {
            // Standard sRGB desktop / IPS panel: slight clarity polish
            targetSaturation = 106;
            targetContrast = 55;
        }

        // Extra slight crispness for low-PPI or smaller secondary monitors so text pops cleanly
        if (monitor.Width <= 1280 && targetContrast < 58)
        {
            targetContrast = 58;
        }

        // 4. Eye-comfortable high-clarity Brightness tailored to panel type & size
        int targetBrightness;
        if (monitor.IsInternal)
        {
            targetBrightness = 82;
        }
        else if (a.DiagonalInches >= 24.0 || monitor.Width >= 1920)
        {
            targetBrightness = 92;
        }
        else
        {
            targetBrightness = 86;
        }

        var adj = new MonitorAdjustment
        {
            Brightness = targetBrightness,
            Contrast = targetContrast,
            ColorTemperatureK = targetTempK,
            Gamma = targetGamma,
            RedGain = 100,
            GreenGain = 100,
            BlueGain = 100,
            Saturation = targetSaturation,
            FilterMode = ColorFilterMode.Normal
        };
        adj.Clamp();
        return adj;
    }

    private static string BuildRecommendationSummary(DisplayProfileAnalysis a)
    {
        var adj = a.OptimizedAdjustment;
        return $"B:{adj.Brightness}% · C:{adj.Contrast}% · {adj.ColorTemperatureK}K · γ{adj.Gamma:0.00} · Sat:{adj.Saturation}%";
    }

    private static byte[]? ReadEdidBytesFromRegistry(string monitorId)
    {
        try
        {
            // DevicePath format: \\?\DISPLAY#VIE2700#5&248adb2e&0&UID4355#{e6f07b5f-...}
            if (string.IsNullOrWhiteSpace(monitorId)) return null;

            int idx = monitorId.IndexOf("DISPLAY#", StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return null;

            string trimmed = monitorId[(idx + "DISPLAY#".Length)..];
            var parts = trimmed.Split('#');
            if (parts.Length < 2) return null;

            string model = parts[0];
            string instance = parts[1];
            string regPath = $@"SYSTEM\CurrentControlSet\Enum\DISPLAY\{model}\{instance}\Device Parameters";

            using var key = Registry.LocalMachine.OpenSubKey(regPath, writable: false);
            return key?.GetValue("EDID") as byte[];
        }
        catch
        {
            return null;
        }
    }

    public static string FormatConnectionTechnology(uint outputTech, bool isInternal)
    {
        if (isInternal) return "eDP";
        return outputTech switch
        {
            0 => "VGA",
            4 => "DVI",
            5 => "HDMI",
            6 => "LVDS",
            10 => "DisplayPort",
            11 => "eDP",
            15 => "Wireless",
            0x80000000 => "Internal",
            _ => "Display"
        };
    }
}
