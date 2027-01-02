namespace BrightScreen.Core.Math;

/// <summary>
/// Converts correlated color temperature in Kelvin (1900K - 10000K) to normalized RGB multipliers.
/// Normalized so that 6500K yields exact (1.0, 1.0, 1.0) with zero color cast.
/// </summary>
public static class ColorTemperature
{
    private static readonly (double R, double G, double B) Ref6500 = RawTannerHelland(6500);

    public static (double R, double G, double B) KelvinToRgbMultipliers(double kelvin)
    {
        kelvin = System.Math.Clamp(kelvin, 1900.0, 10000.0);
        if (System.Math.Abs(kelvin - 6500.0) < 0.5)
        {
            return (1.0, 1.0, 1.0);
        }

        var raw = RawTannerHelland(kelvin);
        double r = raw.R / Ref6500.R;
        double g = raw.G / Ref6500.G;
        double b = raw.B / Ref6500.B;

        double maxChannel = System.Math.Max(r, System.Math.Max(g, b));
        if (maxChannel > 0.0001)
        {
            r /= maxChannel;
            g /= maxChannel;
            b /= maxChannel;
        }

        return (
            System.Math.Clamp(r, 0.0, 1.0),
            System.Math.Clamp(g, 0.0, 1.0),
            System.Math.Clamp(b, 0.0, 1.0)
        );
    }

    private static (double R, double G, double B) RawTannerHelland(double kelvin)
    {
        double temp = kelvin / 100.0;
        double r, g, b;

        if (temp <= 66.0)
        {
            r = 255.0;
        }
        else
        {
            r = 329.698727446 * System.Math.Pow(temp - 60.0, -0.1332047592);
            r = System.Math.Clamp(r, 0.0, 255.0);
        }

        if (temp <= 66.0)
        {
            g = 99.4708025861 * System.Math.Log(temp) - 161.1195681661;
        }
        else
        {
            g = 288.1221695283 * System.Math.Pow(temp - 60.0, -0.0755148492);
        }
        g = System.Math.Clamp(g, 0.0, 255.0);

        if (temp >= 66.0)
        {
            b = 255.0;
        }
        else if (temp <= 19.0)
        {
            b = 0.0;
        }
        else
        {
            b = 138.5177312231 * System.Math.Log(temp - 10.0) - 305.0447927307;
            b = System.Math.Clamp(b, 0.0, 255.0);
        }

        return (r / 255.0, g / 255.0, b / 255.0);
    }
}
