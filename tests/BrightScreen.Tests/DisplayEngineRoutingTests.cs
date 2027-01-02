using BrightScreen.Core.Models;
using BrightScreen.Core.Native;
using Xunit;

namespace BrightScreen.Tests;

public sealed class DisplayEngineRoutingTests
{
    [Fact]
    public void UnverifiedDdcMonitor_AutoRoutesToSoftwareGpuLut()
    {
        // Matches real monitors like H270 where GetMonitorCapabilities fails while VCP stub responds
        var monitor = new MonitorInfo
        {
            SupportsDdcBrightness = true,
            DdcBrightnessVerified = false,
            SupportsDdcContrast = true,
            DdcContrastVerified = false,
            SupportsGammaRamp = true
        };

        DisplayEngine.ResolveChannels(monitor, ControlMode.Auto, MonitorControlOverride.Auto,
            out bool hwB, out bool swB, out bool hwC, out bool swC);

        Assert.False(hwB);
        Assert.True(swB);
        Assert.False(hwC);
        Assert.True(swC);
        Assert.Equal("GPU LUT", DisplayEngine.GetEffectiveBadge(monitor, ControlMode.Auto, MonitorControlOverride.Auto));
    }

    [Fact]
    public void VerifiedDdcMonitor_AutoRoutesToHardwareDdc()
    {
        var monitor = new MonitorInfo
        {
            SupportsDdcBrightness = true,
            DdcBrightnessVerified = true,
            SupportsDdcContrast = true,
            DdcContrastVerified = true,
            SupportsGammaRamp = true
        };

        DisplayEngine.ResolveChannels(monitor, ControlMode.Auto, MonitorControlOverride.Auto,
            out bool hwB, out bool swB, out bool hwC, out bool swC);

        Assert.True(hwB);
        Assert.False(swB);
        Assert.True(hwC);
        Assert.False(swC);
        Assert.Equal("DDC/CI", DisplayEngine.GetEffectiveBadge(monitor, ControlMode.Auto, MonitorControlOverride.Auto));
    }

    [Fact]
    public void LaptopWmiDisplay_AutoUsesWmiForBrightnessAndGpuLutForContrast()
    {
        var laptop = new MonitorInfo
        {
            SupportsWmiBrightness = true,
            SupportsGammaRamp = true
        };

        DisplayEngine.ResolveChannels(laptop, ControlMode.Auto, MonitorControlOverride.Auto,
            out bool hwB, out bool swB, out bool hwC, out bool swC);

        Assert.True(hwB);
        Assert.False(swB);
        Assert.False(hwC);
        Assert.True(swC);
        Assert.Equal("WMI", DisplayEngine.GetEffectiveBadge(laptop, ControlMode.Auto, MonitorControlOverride.Auto));
    }

    [Fact]
    public void HybridBothOverride_DrivesBothHardwareAndSoftwareSimultaneously()
    {
        var monitor = new MonitorInfo
        {
            SupportsDdcBrightness = true,
            DdcBrightnessVerified = false,
            SupportsDdcContrast = true,
            DdcContrastVerified = false,
            SupportsGammaRamp = true
        };

        DisplayEngine.ResolveChannels(monitor, ControlMode.Auto, MonitorControlOverride.HybridBoth,
            out bool hwB, out bool swB, out bool hwC, out bool swC);

        Assert.True(hwB);
        Assert.True(swB);
        Assert.True(hwC);
        Assert.True(swC);
        Assert.Equal("Gibrid", DisplayEngine.GetEffectiveBadge(monitor, ControlMode.Auto, MonitorControlOverride.HybridBoth));
    }

    [Fact]
    public void HdrMonitor_ReportsHdrDwmBadgeWhenSoftwareActive()
    {
        var hdrMonitor = new MonitorInfo
        {
            IsHdrActive = true,
            SupportsGammaRamp = true
        };

        Assert.Equal("HDR+DWM", DisplayEngine.GetEffectiveBadge(hdrMonitor, ControlMode.Auto, MonitorControlOverride.Auto));
    }

    [Fact]
    public void MonitorAdjustmentLerpAndSanitize_InterpolateContinuouslyAndGuardNaN()
    {
        var a = MonitorAdjustment.CreateNeutral(20.0, 40.0);
        var b = MonitorAdjustment.CreateNeutral(120.0, 80.0);
        b.ColorTemperatureK = 3500.0;

        var mid = MonitorAdjustment.Lerp(a, b, 0.5);
        Assert.Equal(70.0, mid.Brightness, 3);
        Assert.Equal(60.0, mid.Contrast, 3);
        Assert.Equal(5000.0, mid.ColorTemperatureK, 3);

        var corrupted = new MonitorAdjustment { Brightness = double.NaN, Contrast = double.PositiveInfinity, Gamma = double.NegativeInfinity };
        corrupted.Clamp();
        Assert.Equal(100.0, corrupted.Brightness, 3);
        Assert.Equal(50.0, corrupted.Contrast, 3);
        Assert.Equal(1.0, corrupted.Gamma, 3);
    }
}
