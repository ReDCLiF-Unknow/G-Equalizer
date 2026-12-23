using System.Globalization;
using System.Text.RegularExpressions;

namespace GamingEqualizer;

public static class AutoEQImporter
{
    private static readonly int[] BandFrequencies = { 32, 64, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 };

    private const double BandQ    = 1.41;
    private const double DefaultQ = 0.71;   // for shelves written without a Q

    private record Filter(string Type, double Fc, double Gain, double Q)
    {
        public double ResponseDb(double f) => Type switch
        {
            "LS" or "LSC" => Biquad.LowShelfDb(f, Fc, Gain, Q),
            "HS" or "HSC" => Biquad.HighShelfDb(f, Fc, Gain, Q),
            _             => Biquad.PeakingDb(f, Fc, Gain, Q)
        };
    }

    // "Filter 1: ON PK Fc 105 Hz Gain 6.6 dB Q 0.69", and the same with LSC/HSC. AutoEQ's own
    // files use a shelf for the bass and another for the treble, so skipping them loses most
    // of the correction.
    private static readonly Regex FilterRx = new(
        @"Filter\s+\d+\s*:\s*ON\s+(PK|LSC?|HSC?)\s+Fc\s+([\d.]+)\s*Hz\s+Gain\s+([+-]?[\d.]+)\s*dB(?:\s+Q\s+([\d.]+))?",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Parse an AutoEQ parametric EQ .txt file and return gains for our ten fixed bands.
    /// Returns null if the file cannot be parsed.
    /// </summary>
    public static float[]? Import(string filePath)
    {
        string[] lines;
        try { lines = File.ReadAllLines(filePath); }
        catch { return null; }

        var filters = new List<Filter>();
        foreach (var line in lines)
        {
            var m = FilterRx.Match(line);
            if (!m.Success) continue;

            if (!TryNumber(m.Groups[2].Value, out double fc)) continue;
            if (!TryNumber(m.Groups[3].Value, out double gain)) continue;
            double q = DefaultQ;
            if (m.Groups[4].Success && !TryNumber(m.Groups[4].Value, out q)) continue;
            if (fc <= 0 || fc > 20000 || q <= 0) continue;

            filters.Add(new Filter(m.Groups[1].Value.ToUpperInvariant(), fc, gain, q));
        }

        return filters.Count == 0 ? null : FitBands(filters);
    }

    /// <summary>
    /// Finds band gains whose combined curve passes through the file's curve at each band
    /// centre. Copying the curve's values straight onto the sliders would overshoot, because
    /// neighbouring bands overlap and add up.
    /// </summary>
    private static float[] FitBands(List<Filter> filters)
    {
        double[] target = BandFrequencies.Select(f => filters.Sum(x => x.ResponseDb(f))).ToArray();
        double[] gains  = target.Select(t => Math.Clamp(t, -12, 12)).ToArray();

        for (int pass = 0; pass < 30; pass++)
        {
            double[] actual = BandFrequencies
                .Select(f => gains.Select((g, i) => Biquad.PeakingDb(f, BandFrequencies[i], g, BandQ)).Sum())
                .ToArray();
            for (int i = 0; i < gains.Length; i++)
                gains[i] = Math.Clamp(gains[i] + 0.7 * (target[i] - actual[i]), -12, 12);
        }

        return gains.Select(g => (float)Math.Round(g, 1) + 0f).ToArray();
    }

    private static bool TryNumber(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
}
