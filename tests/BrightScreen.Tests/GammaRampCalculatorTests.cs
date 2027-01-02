using BrightScreen.Core.Math;
using BrightScreen.Core.Models;
using Xunit;

namespace BrightScreen.Tests;

public sealed class GammaRampCalculatorTests
{
    [Fact]
    public void NeutralAdjustment_MatchesIdentityRampWithZeroOverlay()
    {
        var adj = MonitorAdjustment.CreateNeutral(brightness: 100, contrast: 50);
        var result = GammaRampCalculator.Calculate(adj, applySoftwareBrightness: true, applySoftwareContrast: true);

        Assert.Equal(768, result.FullRangeRamp.Length);
        Assert.False(result.IsBlackoutRequested);
        Assert.Equal(0.0, result.FallbackOverlayOpacity, 5);
        Assert.Equal((ushort)0, result.FullRangeRamp[0]);
        Assert.Equal((ushort)65280, result.FullRangeRamp[255]);
        Assert.Equal((ushort)65280, result.FullRangeRamp[511]);
        Assert.Equal((ushort)65280, result.FullRangeRamp[767]);
    }

    [Fact]
    public void ZeroPercentBrightness_ProducesTruePitchBlackAndBlackoutOverlayFallback()
    {
        var adj = MonitorAdjustment.CreateNeutral(brightness: 0, contrast: 50);
        var result = GammaRampCalculator.Calculate(adj, applySoftwareBrightness: true, applySoftwareContrast: false);

        Assert.True(result.IsBlackoutRequested);
        // Full-range GPU LUT outputs pure zero across all 256 levels (true screen-off pitch black)
        Assert.Equal((ushort)0, result.FullRangeRamp[0]);
        Assert.Equal((ushort)0, result.FullRangeRamp[128]);
        Assert.Equal((ushort)0, result.FullRangeRamp[255]);

        // GDI-safe fallback keeps GDI ramp valid and relies on 99.5% black overlay
        Assert.True(result.GdiSafeRamp[255] >= 35000);
        Assert.True(result.FallbackOverlayOpacity >= 0.99);
    }

    [Fact]
    public void MaxOverdriveBoost130_LiftsMidtonesSignificantlyAboveNatural100WithoutOverflow()
    {
        var natural = MonitorAdjustment.CreateNeutral(brightness: 100, contrast: 50);
        var boosted = MonitorAdjustment.CreateNeutral(brightness: 130, contrast: 50);

        var natRes = GammaRampCalculator.Calculate(natural, applySoftwareBrightness: true, applySoftwareContrast: false);
        var boostRes = GammaRampCalculator.Calculate(boosted, applySoftwareBrightness: true, applySoftwareContrast: false);

        // Midgray (index 128) should be dramatically brighter at 130% MAX Boost than at 100%
        Assert.True(boostRes.FullRangeRamp[128] > natRes.FullRangeRamp[128] + 12000);
        // Peak white remains clamped cleanly within 16-bit LUT ceiling
        Assert.InRange(boostRes.FullRangeRamp[255], (ushort)64000, (ushort)65280);
        Assert.Equal(0.0, boostRes.FallbackOverlayOpacity, 5);
    }

    [Fact]
    public void WarmAndRgbGains_ScaleChannelsProportionally()
    {
        var adj = MonitorAdjustment.CreateNeutral();
        adj.ColorTemperatureK = 3500;
        adj.RedGain = 100;
        adj.GreenGain = 80;
        adj.BlueGain = 60;

        var result = GammaRampCalculator.Calculate(adj, applySoftwareBrightness: false, applySoftwareContrast: false);

        ushort rMax = result.FullRangeRamp[255];
        ushort gMax = result.FullRangeRamp[256 + 255];
        ushort bMax = result.FullRangeRamp[512 + 255];

        Assert.True(rMax > gMax);
        Assert.True(gMax > bMax);
    }

    [Fact]
    public void HigherContrast_SteepensMidtoneSlope()
    {
        var low = MonitorAdjustment.CreateNeutral(100, 15);
        var high = MonitorAdjustment.CreateNeutral(100, 90);

        var lowRes = GammaRampCalculator.Calculate(low, applySoftwareBrightness: false, applySoftwareContrast: true);
        var highRes = GammaRampCalculator.Calculate(high, applySoftwareBrightness: false, applySoftwareContrast: true);

        Assert.True(highRes.FullRangeRamp[64] < lowRes.FullRangeRamp[64]);
        Assert.True(highRes.FullRangeRamp[192] > lowRes.FullRangeRamp[192]);
    }

    [Fact]
    public void ProjectToGdiSafeRamp_KeepsAllEntriesWithinGdiDeviationLimit()
    {
        var extreme = new ushort[768];
        Array.Fill(extreme, (ushort)0);

        var projected = GammaRampCalculator.ProjectToGdiSafeRamp(extreme);

        for (int c = 0; c < 3; c++)
        {
            for (int i = 0; i < 256; i++)
            {
                int identity = i * 256;
                int diff = System.Math.Abs(projected[c * 256 + i] - identity);
                Assert.True(diff <= 31000, $"Deviation {diff} exceeded safe GDI envelope at channel {c}, index {i}");
            }
        }
    }

    [Fact]
    public void DimmedLeftoverBaseline_IsRejectedSoDoubleDimmingNeverOccurs()
    {
        var dimmedBaseline = new ushort[768];
        for (int i = 0; i < 256; i++)
        {
            ushort v = (ushort)(i * 256 * 0.70);
            dimmedBaseline[i] = dimmedBaseline[256 + i] = dimmedBaseline[512 + i] = v;
        }

        Assert.False(GammaRampCalculator.IsHealthyBaselineRamp(dimmedBaseline));

        var adj = MonitorAdjustment.CreateNeutral(100, 50);
        var res = GammaRampCalculator.Calculate(adj, applySoftwareBrightness: true, applySoftwareContrast: true, baselineRamp: dimmedBaseline);
        Assert.Equal((ushort)65280, res.FullRangeRamp[255]);
    }

    [Fact]
    public void AreRampsClose_DetectsExternalReset()
    {
        var id = GammaRampCalculator.CreateIdentityRamp();
        var adj = MonitorAdjustment.CreateNeutral(40, 50);
        var dimmed = GammaRampCalculator.Calculate(adj, true, false).FullRangeRamp;

        Assert.True(GammaRampCalculator.AreRampsClose(id, GammaRampCalculator.CreateIdentityRamp()));
        Assert.False(GammaRampCalculator.AreRampsClose(id, dimmed));
    }
}
