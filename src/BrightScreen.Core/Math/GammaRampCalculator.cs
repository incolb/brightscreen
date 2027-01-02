using BrightScreen.Core.Models;

namespace BrightScreen.Core.Math;

public sealed record GammaRampResult(
    ushort[] FullRangeRamp,
    ushort[] GdiSafeRamp,
    double FallbackOverlayOpacity,
    bool IsBlackoutRequested);

/// <summary>
/// Generates 256x3 16-bit Windows GDI gamma ramps supporting the FULL potential of every display:
/// - 0%       : True pitch-black blackout (0.00 output — screen-off dark!)
/// - 1%..100% : Smooth full-range perceptual dimming to native 100% brightness
/// - 101..130%: Luminance Overdrive Boost (smooth midtone/shadow gamma lift + soft-knee gain boost)
/// - Contrast : 0% (0.28x ultra-soft) .. 50% (1.00x exact neutral) .. 100% (2.10x punchy S-curve)
/// </summary>
public static class GammaRampCalculator
{
    public const double GdiSafeBrightnessFloor = 0.56;

    public static ushort[] CreateIdentityRamp()
    {
        var ramp = new ushort[768];
        for (int i = 0; i < 256; i++)
        {
            ushort value = (ushort)(i * 256);
            ramp[i] = value;
            ramp[256 + i] = value;
            ramp[512 + i] = value;
        }
        return ramp;
    }

    public static bool IsHealthyBaselineRamp(ushort[]? ramp)
    {
        if (ramp is not { Length: 768 }) return false;
        return ramp[255] >= 62000 && ramp[511] >= 62000 && ramp[767] >= 62000;
    }

    public static GammaRampResult Calculate(
        MonitorAdjustment adjustment,
        bool applySoftwareBrightness,
        bool applySoftwareContrast,
        ushort[]? baselineRamp = null)
    {
        double clampedB = System.Math.Clamp(adjustment.Brightness, MonitorAdjustment.MinBrightness, MonitorAdjustment.MaxBrightness);
        bool isBlackout = applySoftwareBrightness && clampedB <= 0.05;

        double targetBrightness = 1.0;
        double boostRatio = 0.0;

        if (clampedB > MonitorAdjustment.NaturalBrightness)
        {
            boostRatio = (clampedB - MonitorAdjustment.NaturalBrightness) /
                         (MonitorAdjustment.MaxBrightness - MonitorAdjustment.NaturalBrightness);
            targetBrightness = 1.0;
        }
        else if (applySoftwareBrightness)
        {
            if (clampedB <= 0.05)
            {
                targetBrightness = 0.0;
            }
            else
            {
                double normalized = clampedB / 100.0;
                targetBrightness = System.Math.Pow(normalized, 1.12);
            }
        }

        // Punchy cinematic Contrast curve: 0% => 0.24x ultra-soft, 50% => 1.00x exact neutral, 100% => 2.35x deep rich contrast
        double contrastFactor = 1.0;
        if (applySoftwareContrast)
        {
            double c = System.Math.Clamp(adjustment.Contrast, 0.0, 100.0);
            contrastFactor = c <= 50.0
                ? 0.24 + (c / 50.0) * 0.76
                : 1.0 + ((c - 50.0) / 50.0) * 1.35;
        }

        double baseGamma = System.Math.Clamp(adjustment.Gamma, MonitorAdjustment.MinGamma, MonitorAdjustment.MaxGamma);
        double effectiveGamma = baseGamma * (1.0 + boostRatio * 0.45);
        double invGamma = 1.0 / effectiveGamma;
        double boostGain = 1.0 + boostRatio * 0.36;

        var (tempR, tempG, tempB) = ColorTemperature.KelvinToRgbMultipliers(adjustment.ColorTemperatureK);
        double gainR = System.Math.Clamp(adjustment.RedGain, MonitorAdjustment.MinRgbGain, MonitorAdjustment.MaxRgbGain) / 100.0;
        double gainG = System.Math.Clamp(adjustment.GreenGain, MonitorAdjustment.MinRgbGain, MonitorAdjustment.MaxRgbGain) / 100.0;
        double gainB = System.Math.Clamp(adjustment.BlueGain, MonitorAdjustment.MinRgbGain, MonitorAdjustment.MaxRgbGain) / 100.0;

        ushort[]? validBaseline = IsHealthyBaselineRamp(baselineRamp) ? baselineRamp : null;

        // 1. Exact full-range GPU LUT ramp (true 0.00 pitch-black -> 1.00 natural -> 1.30 max boost)
        var fullRamp = BuildRamp(
            validBaseline,
            contrastFactor,
            invGamma,
            boostGain,
            targetBrightness * tempR * gainR,
            targetBrightness * tempG * gainG,
            targetBrightness * tempB * gainB);

        // 2. GDI-safe clamped fallback ramp + deep-dim overlay opacity (only used if Windows GDI rejects fullRamp)
        double gdiBrightnessScale;
        double fallbackOverlayOpacity;
        if (targetBrightness >= GdiSafeBrightnessFloor)
        {
            gdiBrightnessScale = targetBrightness;
            fallbackOverlayOpacity = 0.0;
        }
        else if (targetBrightness <= 0.0001)
        {
            gdiBrightnessScale = GdiSafeBrightnessFloor;
            fallbackOverlayOpacity = 0.995; // True blackout fallback
        }
        else
        {
            gdiBrightnessScale = GdiSafeBrightnessFloor;
            double remainingFactor = System.Math.Clamp(targetBrightness / GdiSafeBrightnessFloor, 0.005, 1.0);
            fallbackOverlayOpacity = System.Math.Clamp(1.0 - remainingFactor, 0.0, 0.995);
        }

        var gdiSafeRaw = BuildRamp(
            validBaseline,
            contrastFactor,
            invGamma,
            boostGain,
            gdiBrightnessScale * tempR * gainR,
            gdiBrightnessScale * tempG * gainG,
            gdiBrightnessScale * tempB * gainB);

        var gdiSafeRamp = ProjectToGdiSafeRamp(gdiSafeRaw, 0.0);

        return new GammaRampResult(fullRamp, gdiSafeRamp, fallbackOverlayOpacity, isBlackout);
    }

    private static ushort[] BuildRamp(
        ushort[]? baselineRamp,
        double contrastFactor,
        double invGamma,
        double boostGain,
        double multR,
        double multG,
        double multB)
    {
        var ramp = new ushort[768];
        bool hasBaseline = baselineRamp is { Length: 768 };

        for (int i = 0; i < 256; i++)
        {
            double baseR = hasBaseline ? baselineRamp![i] / 65535.0 : i / 255.0;
            double baseG = hasBaseline ? baselineRamp![256 + i] / 65535.0 : i / 255.0;
            double baseB = hasBaseline ? baselineRamp![512 + i] / 65535.0 : i / 255.0;

            ramp[i] = ComputeChannelSample(baseR, contrastFactor, invGamma, boostGain, multR);
            ramp[256 + i] = ComputeChannelSample(baseG, contrastFactor, invGamma, boostGain, multG);
            ramp[512 + i] = ComputeChannelSample(baseB, contrastFactor, invGamma, boostGain, multB);
        }

        return ramp;
    }

    public static ushort[] ProjectToGdiSafeRamp(ushort[] ramp, double blendToIdentity = 0.0)
    {
        var result = new ushort[768];
        const int maxDeviation = 31000;

        for (int c = 0; c < 3; c++)
        {
            int offset = c * 256;
            for (int i = 0; i < 256; i++)
            {
                int identity = i * 256;
                int desired = ramp[offset + i];
                if (blendToIdentity > 0.0)
                {
                    desired = (int)System.Math.Round(desired * (1.0 - blendToIdentity) + identity * blendToIdentity);
                }

                int clamped = System.Math.Clamp(desired, System.Math.Max(0, identity - maxDeviation), System.Math.Min(65535, identity + maxDeviation));
                result[offset + i] = (ushort)clamped;
            }
        }

        return result;
    }

    public static bool AreRampsClose(ushort[]? a, ushort[]? b, int tolerance = 400)
    {
        if (a is not { Length: 768 } || b is not { Length: 768 }) return false;
        int[] indices = [0, 32, 64, 128, 192, 255];
        for (int c = 0; c < 3; c++)
        {
            int offset = c * 256;
            foreach (int i in indices)
            {
                if (System.Math.Abs(a[offset + i] - b[offset + i]) > tolerance)
                {
                    return false;
                }
            }
        }
        return true;
    }

    private static ushort ComputeChannelSample(double x, double contrast, double invGamma, double boostGain, double channelMult)
    {
        if (channelMult <= 0.00001) return 0;

        double v = x <= 0.0 ? 0.0 : System.Math.Pow(System.Math.Clamp(x, 0.0, 1.0), invGamma);

        if (System.Math.Abs(contrast - 1.0) > 0.0001)
        {
            if (contrast > 1.0)
            {
                // Smooth cinematic S-curve shoulder/toe preserves highlight & shadow detail at high contrast
                double centered = (v - 0.5) * contrast;
                double softS = 0.5 + 0.5 * System.Math.Tanh(centered * 2.0) / System.Math.Tanh(contrast);
                double linear = System.Math.Clamp(centered + 0.5, 0.0, 1.0);
                // Blend 65% smooth S-curve + 35% linear punch for crisp, vivid contrast without harsh clipping
                v = 0.65 * softS + 0.35 * linear;
            }
            else
            {
                v = (v - 0.5) * contrast + 0.5;
            }
        }

        v = System.Math.Clamp(v, 0.0, 1.0);

        // Soft-knee highlight compression when boosting > 100% so image becomes dramatically brighter without harsh clipping
        if (boostGain > 1.0001)
        {
            double boosted = v * boostGain;
            if (boosted > 0.85)
            {
                double excess = boosted - 0.85;
                boosted = 0.85 + 0.15 * System.Math.Tanh(excess / 0.25);
            }
            v = boosted;
        }

        v = System.Math.Clamp(v * channelMult, 0.0, 1.0);
        return (ushort)System.Math.Round(v * 65280.0);
    }
}
