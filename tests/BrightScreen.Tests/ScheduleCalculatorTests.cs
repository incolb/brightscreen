using BrightScreen.Core.Models;
using BrightScreen.Core.Services;
using Xunit;

namespace BrightScreen.Tests;

public sealed class ScheduleCalculatorTests
{
    private static AppSettings CreateSampleSettings() => new()
    {
        DayStartHour = 7,
        DayStartMinute = 0,
        NightStartHour = 21,
        NightStartMinute = 0,
        ScheduleTransitionMinutes = 30,
        DayBrightness = 90,
        DayContrast = 50,
        DayColorTemperatureK = 6500,
        NightBrightness = 30,
        NightContrast = 40,
        NightColorTemperatureK = 3500
    };

    [Fact]
    public void Midday_ReturnsPureDayProfile()
    {
        var s = CreateSampleSettings();
        var snap = ScheduleCalculator.Evaluate(s, new TimeOnly(13, 0));

        Assert.Equal(0.0, snap.NightFactor, 5);
        Assert.Equal(90, snap.Brightness);
        Assert.Equal(6500, snap.ColorTemperatureK);
        Assert.False(snap.IsNightActive);
    }

    [Fact]
    public void LateNightAcrossMidnight_ReturnsPureNightProfile()
    {
        var s = CreateSampleSettings();
        var snap = ScheduleCalculator.Evaluate(s, new TimeOnly(2, 30));

        Assert.Equal(1.0, snap.NightFactor, 5);
        Assert.Equal(30, snap.Brightness);
        Assert.Equal(3500, snap.ColorTemperatureK);
        Assert.True(snap.IsNightActive);
    }

    [Fact]
    public void DuskExactCenter_IsHalfwayBetweenDayAndNight()
    {
        var s = CreateSampleSettings();
        var snap = ScheduleCalculator.Evaluate(s, new TimeOnly(21, 0));

        Assert.Equal(0.5, snap.NightFactor, 3);
        Assert.Equal(60, snap.Brightness);
        Assert.Equal(5000, snap.ColorTemperatureK);
    }

    [Fact]
    public void DawnRamp_TransitionsSmoothlyFromNightToDay()
    {
        var s = CreateSampleSettings();
        var early = ScheduleCalculator.Evaluate(s, new TimeOnly(6, 50));
        var center = ScheduleCalculator.Evaluate(s, new TimeOnly(7, 0));
        var late = ScheduleCalculator.Evaluate(s, new TimeOnly(7, 10));

        Assert.True(early.NightFactor > center.NightFactor);
        Assert.True(center.NightFactor > late.NightFactor);
        Assert.True(early.Brightness < center.Brightness);
        Assert.True(center.Brightness < late.Brightness);
    }
}
