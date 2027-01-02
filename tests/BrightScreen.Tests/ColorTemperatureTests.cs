using BrightScreen.Core.Math;
using Xunit;

namespace BrightScreen.Tests;

public sealed class ColorTemperatureTests
{
    [Fact]
    public void Neutral6500K_ReturnsExactUnitMultipliers()
    {
        var (r, g, b) = ColorTemperature.KelvinToRgbMultipliers(6500);

        Assert.Equal(1.0, r, 5);
        Assert.Equal(1.0, g, 5);
        Assert.Equal(1.0, b, 5);
    }

    [Fact]
    public void WarmTemperature_SuppressesBlueAndKeepsRedDominant()
    {
        var (r, g, b) = ColorTemperature.KelvinToRgbMultipliers(3000);

        Assert.Equal(1.0, r, 4);
        Assert.InRange(g, 0.55, 0.85);
        Assert.InRange(b, 0.20, 0.55);
        Assert.True(r > g && g > b);
    }

    [Fact]
    public void CoolTemperature_KeepsBlueDominantAndReducesRed()
    {
        var (r, g, b) = ColorTemperature.KelvinToRgbMultipliers(9500);

        Assert.Equal(1.0, b, 4);
        Assert.True(b >= g && g >= r);
        Assert.InRange(r, 0.70, 0.95);
    }

    [Theory]
    [InlineData(500)]
    [InlineData(1900)]
    [InlineData(4500)]
    [InlineData(6500)]
    [InlineData(10000)]
    [InlineData(25000)]
    public void AllInputs_ClampAndStayWithinValidRange(int kelvin)
    {
        var (r, g, b) = ColorTemperature.KelvinToRgbMultipliers(kelvin);

        Assert.InRange(r, 0.0, 1.0);
        Assert.InRange(g, 0.0, 1.0);
        Assert.InRange(b, 0.0, 1.0);
        Assert.Equal(1.0, System.Math.Max(r, System.Math.Max(g, b)), 4);
    }
}
