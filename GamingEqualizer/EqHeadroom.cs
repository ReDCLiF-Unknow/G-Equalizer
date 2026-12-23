namespace GamingEqualizer;

/// <summary>
/// Works out how far the signal has to be turned down so the EQ's own boosts cannot clip.
/// </summary>
public static class EqHeadroom
{
    /// <summary>Minimum attenuation, and the fixed value used up to 3.0.4. Kept as a floor so
    /// presets that already fit inside it sound exactly as loud as before.</summary>
    private const double MinHeadroomDb = 6.0;

    private const double SampleRate = 48000;
    private const double Q          = 1.41;
    private const int    Steps      = 300;   // 20 Hz - 20 kHz, about 30 points per octave

    private static readonly double[] BandFrequencies = { 32, 64, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 };

    /// <summary>
    /// Preamp in dB (zero or below) for one or more channels sharing a single preamp line.
    /// Sound Boost is not included: it is the user asking for more level, so it goes on top.
    /// </summary>
    public static float PreampDb(params float[][] channels)
    {
        double needed = Math.Max(MinHeadroomDb, channels.Max(PeakDb));

        // config.txt carries one decimal. Round towards quieter, or rounding would hand back
        // a little of the overshoot. The epsilon keeps an exact 6.0 from becoming 6.1.
        return (float)(-Math.Ceiling(needed * 10 - 1e-6) / 10);
    }

    /// <summary>
    /// Highest point of the combined curve. Not the largest slider: neighbouring bands
    /// overlap, so PUBG's top slider is +7 dB but its curve reaches +9.
    /// </summary>
    public static double PeakDb(float[] bands)
    {
        double peak = double.NegativeInfinity;
        for (int s = 0; s <= Steps; s++)
        {
            double f = 20 * Math.Pow(1000, (double)s / Steps);
            double total = 0;
            for (int i = 0; i < bands.Length && i < BandFrequencies.Length; i++)
                total += PeakingGainDb(f, BandFrequencies[i], Math.Clamp(bands[i], -12f, 12f));
            peak = Math.Max(peak, total);
        }
        return peak;
    }

    // Magnitude of a standard (RBJ cookbook) peaking biquad.
    private static double PeakingGainDb(double f, double centre, double gainDb)
    {
        if (gainDb == 0) return 0;

        double a     = Math.Pow(10, gainDb / 40);
        double w0    = 2 * Math.PI * centre / SampleRate;
        double alpha = Math.Sin(w0) / (2 * Q);
        double b1    = -2 * Math.Cos(w0);
        double w     = 2 * Math.PI * f / SampleRate;

        double PowerOf(double c0, double c2)
        {
            double re = c0 + b1 * Math.Cos(w) + c2 * Math.Cos(2 * w);
            double im = b1 * Math.Sin(w) + c2 * Math.Sin(2 * w);
            return re * re + im * im;
        }

        return 10 * Math.Log10(
            PowerOf(1 + alpha * a, 1 - alpha * a) / PowerOf(1 + alpha / a, 1 - alpha / a));
    }
}
