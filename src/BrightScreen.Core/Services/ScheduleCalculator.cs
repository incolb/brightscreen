using BrightScreen.Core.Models;

namespace BrightScreen.Core.Services;

public sealed record ScheduleSnapshot(
    double NightFactor,
    int Brightness,
    int Contrast,
    int ColorTemperatureK,
    bool IsNightActive);

/// <summary>
/// Computes smooth time-of-day transitions between Daytime and Nighttime profiles,
/// handling midnight wrap-around and configurable transition ramps cleanly.
/// </summary>
public static class ScheduleCalculator
{
    public static ScheduleSnapshot Evaluate(AppSettings settings, TimeOnly now)
    {
        double nowMin = now.Hour * 60.0 + now.Minute + now.Second / 60.0;
        double dayStart = settings.DayStartHour * 60.0 + settings.DayStartMinute;
        double nightStart = settings.NightStartHour * 60.0 + settings.NightStartMinute;
        double transition = System.Math.Clamp(settings.ScheduleTransitionMinutes, 0, 180);

        double nightFactor = ComputeNightFactor(nowMin, dayStart, nightStart, transition);

        int brightness = LerpInt(settings.DayBrightness, settings.NightBrightness, nightFactor);
        int contrast = LerpInt(settings.DayContrast, settings.NightContrast, nightFactor);
        int tempK = LerpInt(settings.DayColorTemperatureK, settings.NightColorTemperatureK, nightFactor);

        return new ScheduleSnapshot(
            nightFactor,
            System.Math.Clamp(brightness, 0, (int)MonitorAdjustment.MaxBrightness),
            System.Math.Clamp(contrast, 0, 100),
            System.Math.Clamp(tempK, (int)MonitorAdjustment.MinColorTempK, (int)MonitorAdjustment.MaxColorTempK),
            nightFactor >= 0.5);
    }

    public static double ComputeNightFactor(double nowMin, double dayStart, double nightStart, double transitionMinutes)
    {
        const double minutesPerDay = 1440.0;
        nowMin = ((nowMin % minutesPerDay) + minutesPerDay) % minutesPerDay;
        dayStart = ((dayStart % minutesPerDay) + minutesPerDay) % minutesPerDay;
        nightStart = ((nightStart % minutesPerDay) + minutesPerDay) % minutesPerDay;

        if (System.Math.Abs(dayStart - nightStart) < 0.001)
        {
            return 0.0;
        }

        // Distances forward from dayStart and nightStart around the 24h clock
        double sinceDay = ForwardDistance(dayStart, nowMin);
        double dayDuration = ForwardDistance(dayStart, nightStart);
        double sinceNight = ForwardDistance(nightStart, nowMin);
        double nightDuration = minutesPerDay - dayDuration;

        bool inDayWindow = sinceDay < dayDuration;

        if (transitionMinutes <= 0.001)
        {
            return inDayWindow ? 0.0 : 1.0;
        }

        double halfRamp = System.Math.Min(transitionMinutes / 2.0, System.Math.Min(dayDuration, nightDuration) / 2.0);
        if (halfRamp <= 0.001)
        {
            return inDayWindow ? 0.0 : 1.0;
        }

        // Near dusk (nightStart): smoothstep from 0 -> 1 across [nightStart - halfRamp, nightStart + halfRamp]
        double signedToNight = SignedShortestDistance(nightStart, nowMin);
        if (System.Math.Abs(signedToNight) <= halfRamp)
        {
            double t = (signedToNight + halfRamp) / (2.0 * halfRamp);
            return SmoothStep(t);
        }

        // Near dawn (dayStart): smoothstep from 1 -> 0 across [dayStart - halfRamp, dayStart + halfRamp]
        double signedToDay = SignedShortestDistance(dayStart, nowMin);
        if (System.Math.Abs(signedToDay) <= halfRamp)
        {
            double t = (signedToDay + halfRamp) / (2.0 * halfRamp);
            return 1.0 - SmoothStep(t);
        }

        return inDayWindow ? 0.0 : 1.0;
    }

    private static double ForwardDistance(double from, double to)
    {
        double diff = to - from;
        return diff < 0 ? diff + 1440.0 : diff;
    }

    private static double SignedShortestDistance(double center, double point)
    {
        double diff = point - center;
        if (diff > 720.0) diff -= 1440.0;
        if (diff < -720.0) diff += 1440.0;
        return diff;
    }

    private static double SmoothStep(double t)
    {
        t = System.Math.Clamp(t, 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }

    private static int LerpInt(int a, int b, double t)
    {
        return (int)System.Math.Round(a + (b - a) * t);
    }
}
