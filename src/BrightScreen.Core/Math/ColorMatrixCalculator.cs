using BrightScreen.Core.Models;

namespace BrightScreen.Core.Math;

/// <summary>
/// Builds 5x5 row-major RGBA transformation matrices for Windows Magnification API
/// (MagSetFullscreenColorEffect), where out = in * M.
/// </summary>
public static class ColorMatrixCalculator
{
    private const float LumaR = 0.2126f;
    private const float LumaG = 0.7152f;
    private const float LumaB = 0.0722f;

    public static float[] CreateIdentity() =>
    [
        1f, 0f, 0f, 0f, 0f,
        0f, 1f, 0f, 0f, 0f,
        0f, 0f, 1f, 0f, 0f,
        0f, 0f, 0f, 1f, 0f,
        0f, 0f, 0f, 0f, 1f
    ];

    public static bool IsIdentity(float[] matrix, float epsilon = 0.0005f)
    {
        if (matrix.Length != 25) return false;
        var id = CreateIdentity();
        for (int i = 0; i < 25; i++)
        {
            if (System.Math.Abs(matrix[i] - id[i]) > epsilon)
            {
                return false;
            }
        }
        return true;
    }

    public static float[] CreateSaturation(float saturation)
    {
        float s = System.Math.Clamp(saturation, 0f, 2f);
        float inv = 1f - s;
        float r = inv * LumaR;
        float g = inv * LumaG;
        float b = inv * LumaB;

        return
        [
            r + s, r,     r,     0f, 0f,
            g,     g + s, g,     0f, 0f,
            b,     b,     b + s, 0f, 0f,
            0f,    0f,    0f,    1f, 0f,
            0f,    0f,    0f,    0f, 1f
        ];
    }

    public static float[] CreateFilter(ColorFilterMode mode) => mode switch
    {
        ColorFilterMode.Grayscale => CreateSaturation(0f),
        ColorFilterMode.Sepia =>
        [
            // Transposed standard sepia matrix for row-vector multiplication (out = in * M)
            0.393f, 0.349f, 0.272f, 0f, 0f,
            0.769f, 0.686f, 0.534f, 0f, 0f,
            0.189f, 0.168f, 0.131f, 0f, 0f,
            0f,     0f,     0f,     1f, 0f,
            0f,     0f,     0f,     0f, 1f
        ],
        ColorFilterMode.Invert =>
        [
            -1f,  0f,  0f, 0f, 0f,
             0f, -1f,  0f, 0f, 0f,
             0f,  0f, -1f, 0f, 0f,
             0f,  0f,  0f, 1f, 0f,
             1f,  1f,  1f, 0f, 1f
        ],
        _ => CreateIdentity()
    };

    public static float[] CreateColorScaleAndContrast(float rScale, float gScale, float bScale, float contrast = 1f)
    {
        float offset = 0.5f * (1f - contrast);
        return
        [
            contrast * rScale, 0f,                0f,                0f, 0f,
            0f,                contrast * gScale, 0f,                0f, 0f,
            0f,                0f,                contrast * bScale, 0f, 0f,
            0f,                0f,                0f,                1f, 0f,
            offset * rScale,   offset * gScale,   offset * bScale,   0f, 1f
        ];
    }

    public static float[] BuildMatrix(
        double saturationPercent,
        ColorFilterMode filterMode,
        MonitorAdjustment? fallbackColorAdjustment = null,
        bool fallbackApplyBrightness = false,
        bool fallbackApplyContrast = false)
    {
        float[] result = CreateIdentity();

        if (fallbackColorAdjustment is not null)
        {
            var (tr, tg, tb) = ColorTemperature.KelvinToRgbMultipliers(fallbackColorAdjustment.ColorTemperatureK);
            double clampedB = System.Math.Clamp(fallbackColorAdjustment.Brightness, MonitorAdjustment.MinBrightness, MonitorAdjustment.MaxBrightness);
            double bright = 1.0;
            if (clampedB > MonitorAdjustment.NaturalBrightness)
            {
                bright = 1.0 + ((clampedB - MonitorAdjustment.NaturalBrightness) / 30.0) * 0.35;
            }
            else if (fallbackApplyBrightness)
            {
                bright = clampedB <= 0.05 ? 0.0 : System.Math.Pow(clampedB / 100.0, 1.12);
            }

            float contrast = 1f;
            if (fallbackApplyContrast)
            {
                double c = System.Math.Clamp(fallbackColorAdjustment.Contrast, 0.0, 100.0);
                contrast = c <= 50.0
                    ? (float)(0.28 + (c / 50.0) * 0.72)
                    : (float)(1.0 + ((c - 50.0) / 50.0) * 1.10);
            }

            float rScale = (float)(bright * tr * (fallbackColorAdjustment.RedGain / 100.0));
            float gScale = (float)(bright * tg * (fallbackColorAdjustment.GreenGain / 100.0));
            float bScale = (float)(bright * tb * (fallbackColorAdjustment.BlueGain / 100.0));
            result = Multiply(result, CreateColorScaleAndContrast(rScale, gScale, bScale, contrast));
        }

        if (System.Math.Abs(saturationPercent - 100.0) > 0.05)
        {
            result = Multiply(result, CreateSaturation((float)(saturationPercent / 100.0)));
        }

        if (filterMode != ColorFilterMode.Normal)
        {
            result = Multiply(result, CreateFilter(filterMode));
        }

        return result;
    }

    public static float[] Multiply(float[] a, float[] b)
    {
        var result = new float[25];
        for (int row = 0; row < 5; row++)
        {
            for (int col = 0; col < 5; col++)
            {
                float sum = 0f;
                for (int k = 0; k < 5; k++)
                {
                    sum += a[row * 5 + k] * b[k * 5 + col];
                }
                result[row * 5 + col] = sum;
            }
        }
        return result;
    }

    public static (float R, float G, float B) TransformPixel(float r, float g, float b, float[] m)
    {
        float outR = r * m[0] + g * m[5] + b * m[10] + m[15] + m[20];
        float outG = r * m[1] + g * m[6] + b * m[11] + m[16] + m[21];
        float outB = r * m[2] + g * m[7] + b * m[12] + m[17] + m[22];
        return (
            System.Math.Clamp(outR, 0f, 1f),
            System.Math.Clamp(outG, 0f, 1f),
            System.Math.Clamp(outB, 0f, 1f)
        );
    }
}
