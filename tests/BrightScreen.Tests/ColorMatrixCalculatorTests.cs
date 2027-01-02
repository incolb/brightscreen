using BrightScreen.Core.Math;
using BrightScreen.Core.Models;
using Xunit;

namespace BrightScreen.Tests;

public sealed class ColorMatrixCalculatorTests
{
    [Fact]
    public void NormalSaturation100_ReturnsIdentityMatrix()
    {
        var matrix = ColorMatrixCalculator.BuildMatrix(100, ColorFilterMode.Normal);
        Assert.True(ColorMatrixCalculator.IsIdentity(matrix));
    }

    [Fact]
    public void GrayscaleFilter_ProducesEqualRgbFromColoredPixel()
    {
        var matrix = ColorMatrixCalculator.BuildMatrix(100, ColorFilterMode.Grayscale);
        var (r, g, b) = ColorMatrixCalculator.TransformPixel(0.8f, 0.2f, 0.4f, matrix);

        Assert.Equal(r, g, 4);
        Assert.Equal(g, b, 4);
        // Expected Rec.709 luminance: 0.2126*0.8 + 0.7152*0.2 + 0.0722*0.4 = 0.3420
        Assert.InRange(r, 0.33f, 0.35f);
    }

    [Fact]
    public void InvertFilter_InvertsChannelsAccurately()
    {
        var matrix = ColorMatrixCalculator.BuildMatrix(100, ColorFilterMode.Invert);
        var (r, g, b) = ColorMatrixCalculator.TransformPixel(0.2f, 0.75f, 1.0f, matrix);

        Assert.Equal(0.8f, r, 4);
        Assert.Equal(0.25f, g, 4);
        Assert.Equal(0.0f, b, 4);
    }

    [Fact]
    public void HighSaturation_PreservesNeutralWhiteAndGray()
    {
        var matrix = ColorMatrixCalculator.BuildMatrix(140, ColorFilterMode.Normal);
        var (wr, wg, wb) = ColorMatrixCalculator.TransformPixel(1.0f, 1.0f, 1.0f, matrix);
        var (gr, gg, gb) = ColorMatrixCalculator.TransformPixel(0.5f, 0.5f, 0.5f, matrix);

        Assert.Equal(1.0f, wr, 4);
        Assert.Equal(1.0f, wg, 4);
        Assert.Equal(1.0f, wb, 4);
        Assert.Equal(0.5f, gr, 4);
        Assert.Equal(0.5f, gg, 4);
        Assert.Equal(0.5f, gb, 4);
    }

    [Fact]
    public void SepiaFilter_WarmsGrayPixel()
    {
        var matrix = ColorMatrixCalculator.BuildMatrix(100, ColorFilterMode.Sepia);
        var (r, g, b) = ColorMatrixCalculator.TransformPixel(0.5f, 0.5f, 0.5f, matrix);

        Assert.True(r > g && g > b);
    }
}
