using BrightScreen.Core.Models;
using BrightScreen.Core.Services;
using Xunit;

namespace BrightScreen.Tests;

public sealed class DisplayAnalyzerTests
{
    private static byte[] BuildSyntheticEdid(
        byte widthCm, byte heightCm, double nativeGamma,
        double rx, double ry, double gx, double gy, double bx, double by, double wx, double wy)
    {
        var edid = new byte[128];
        // Valid EDID 1.3/1.4 header
        edid[0] = 0x00; edid[1] = 0xFF; edid[2] = 0xFF; edid[3] = 0xFF;
        edid[4] = 0xFF; edid[5] = 0xFF; edid[6] = 0xFF; edid[7] = 0x00;

        edid[21] = widthCm;
        edid[22] = heightCm;
        edid[23] = (byte)System.Math.Round(nativeGamma * 100 - 100);

        int rxi = (int)System.Math.Round(rx * 1024);
        int ryi = (int)System.Math.Round(ry * 1024);
        int gxi = (int)System.Math.Round(gx * 1024);
        int gyi = (int)System.Math.Round(gy * 1024);
        int bxi = (int)System.Math.Round(bx * 1024);
        int byi = (int)System.Math.Round(by * 1024);
        int wxi = (int)System.Math.Round(wx * 1024);
        int wyi = (int)System.Math.Round(wy * 1024);

        edid[25] = (byte)(((rxi & 3) << 6) | ((ryi & 3) << 4) | ((gxi & 3) << 2) | (gyi & 3));
        edid[26] = (byte)(((bxi & 3) << 6) | ((byi & 3) << 4) | ((wxi & 3) << 2) | (wyi & 3));
        edid[27] = (byte)(rxi >> 2);
        edid[28] = (byte)(ryi >> 2);
        edid[29] = (byte)(gxi >> 2);
        edid[30] = (byte)(gyi >> 2);
        edid[31] = (byte)(bxi >> 2);
        edid[32] = (byte)(byi >> 2);
        edid[33] = (byte)(wxi >> 2);
        edid[34] = (byte)(wyi >> 2);

        return edid;
    }

    [Fact]
    public void Standard27InchSrgbPanel_ParsesExactSizeGammaGamutAndOptimizedPreset()
    {
        var edid = BuildSyntheticEdid(60, 34, 2.20, 0.64, 0.33, 0.30, 0.60, 0.15, 0.06, 0.3127, 0.3290);
        var monitor = new MonitorInfo { Width = 1920, Height = 1080, IsPrimary = true };

        var analysis = DisplayAnalyzer.AnalyzeFromTelemetry(monitor, edid, 75, "HDMI");

        Assert.True(analysis.HasEdidData);
        Assert.InRange(analysis.DiagonalInches, 26.5, 27.5);
        Assert.Equal(2.20, analysis.NativeGamma, 2);
        Assert.InRange(analysis.SrgbGamutCoveragePercent, 97.0, 103.0);
        Assert.InRange(analysis.NativeWhitePointK, 6350, 6650);
        Assert.Equal(1.00, analysis.OptimizedAdjustment.Gamma, 2);
        Assert.Equal(92, analysis.OptimizedAdjustment.Brightness);
    }

    [Fact]
    public void WashedOutLowGammaCompactPanel_CompensatesGammaAndBoostsCrispness()
    {
        // Narrow gamut + low 1.95 native gamma on a 15" 1024x768 panel
        var edid = BuildSyntheticEdid(30, 23, 1.95, 0.59, 0.34, 0.33, 0.55, 0.16, 0.10, 0.295, 0.305);
        var monitor = new MonitorInfo { Width = 1024, Height = 768 };

        var analysis = DisplayAnalyzer.AnalyzeFromTelemetry(monitor, edid, 60, "Display");

        Assert.InRange(analysis.DiagonalInches, 14.5, 15.5);
        Assert.True(analysis.SrgbGamutCoveragePercent < 86.0);
        // Gamma slider < 1.0 deepens washed-out 1.95 native gamma back toward rich 2.20
        Assert.True(analysis.OptimizedAdjustment.Gamma < 0.94);
        // Narrow gamut gets gentle saturation & contrast boost
        Assert.True(analysis.OptimizedAdjustment.Saturation >= 110);
        Assert.True(analysis.OptimizedAdjustment.Contrast >= 56);
    }

    [Fact]
    public void WideGamutDciP3Panel_AvoidsOversaturation()
    {
        var edid = BuildSyntheticEdid(60, 34, 2.20, 0.68, 0.32, 0.265, 0.69, 0.15, 0.06, 0.3127, 0.3290);
        var monitor = new MonitorInfo { Width = 2560, Height = 1440 };

        var analysis = DisplayAnalyzer.AnalyzeFromTelemetry(monitor, edid, 144, "DisplayPort");

        Assert.True(analysis.SrgbGamutCoveragePercent > 115.0);
        Assert.Equal("Wide-Gamut Display", analysis.PanelClass);
        Assert.True(analysis.OptimizedAdjustment.Saturation <= 100);
    }
}
