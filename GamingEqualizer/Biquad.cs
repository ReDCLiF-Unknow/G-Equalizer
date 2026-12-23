namespace GamingEqualizer;

/// <summary>
/// Gain in dB, at a given frequency, of the standard (RBJ cookbook) filters EqualizerAPO and
/// AutoEQ files use. Shared by the preamp calculation and the AutoEQ importer.
/// </summary>
public static class Biquad
{
    private const double SampleRate = 48000;

    public static double PeakingDb(double f, double fc, double gainDb, double q)
    {
        if (gainDb == 0) return 0;
        var (a, cos, alpha) = Setup(fc, gainDb, q);
        return Magnitude(f,
            1 + alpha * a, -2 * cos, 1 - alpha * a,
            1 + alpha / a, -2 * cos, 1 - alpha / a);
    }

    public static double LowShelfDb(double f, double fc, double gainDb, double q)
    {
        if (gainDb == 0) return 0;
        var (a, cos, alpha) = Setup(fc, gainDb, q);
        double k = 2 * Math.Sqrt(a) * alpha;
        return Magnitude(f,
            a * (a + 1 - (a - 1) * cos + k), 2 * a * (a - 1 - (a + 1) * cos), a * (a + 1 - (a - 1) * cos - k),
            a + 1 + (a - 1) * cos + k,       -2 * (a - 1 + (a + 1) * cos),    a + 1 + (a - 1) * cos - k);
    }

    public static double HighShelfDb(double f, double fc, double gainDb, double q)
    {
        if (gainDb == 0) return 0;
        var (a, cos, alpha) = Setup(fc, gainDb, q);
        double k = 2 * Math.Sqrt(a) * alpha;
        return Magnitude(f,
            a * (a + 1 + (a - 1) * cos + k), -2 * a * (a - 1 + (a + 1) * cos), a * (a + 1 + (a - 1) * cos - k),
            a + 1 - (a - 1) * cos + k,       2 * (a - 1 - (a + 1) * cos),      a + 1 - (a - 1) * cos - k);
    }

    private static (double A, double Cos, double Alpha) Setup(double fc, double gainDb, double q)
    {
        double w0 = 2 * Math.PI * fc / SampleRate;
        return (Math.Pow(10, gainDb / 40), Math.Cos(w0), Math.Sin(w0) / (2 * q));
    }

    private static double Magnitude(double f, double b0, double b1, double b2, double a0, double a1, double a2)
    {
        double w = 2 * Math.PI * f / SampleRate;
        double c1 = Math.Cos(w), s1 = Math.Sin(w), c2 = Math.Cos(2 * w), s2 = Math.Sin(2 * w);

        double Power(double x0, double x1, double x2)
        {
            double re = x0 + x1 * c1 + x2 * c2, im = x1 * s1 + x2 * s2;
            return re * re + im * im;
        }

        return 10 * Math.Log10(Power(b0, b1, b2) / Power(a0, a1, a2));
    }
}
