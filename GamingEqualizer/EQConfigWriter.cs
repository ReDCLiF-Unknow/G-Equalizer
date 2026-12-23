#pragma warning disable CA1416 // Windows-only; device enumeration is guarded by OperatingSystem.IsWindows()

using System.Threading.Tasks;
using NAudio.CoreAudioApi;

namespace GamingEqualizer;

public class EQConfigWriter
{
    /// <summary>
    /// Formats a config line with '.' as the decimal separator regardless of the machine's
    /// locale. EqualizerAPO's configuration reference is explicit that floats are parsed
    /// "using point (.) as the decimal separator", locale-independently — so on a machine set
    /// to a comma locale, current-culture formatting wrote "Gain -3.0 dB" as "Gain -3,0 dB"
    /// and EqualizerAPO could not read it. The Q value on the same line was a hardcoded
    /// "1.41", which is what made the inconsistency visible.
    ///
    /// Every numeric line written to config.txt must go through this.
    /// </summary>
    private static string Inv(FormattableString line) => FormattableString.Invariant(line);

    private static readonly string EqApoDir = @"C:\Program Files\EqualizerAPO\config";
    private static readonly string ConfigPath = Path.Combine(EqApoDir, "config.txt");

    private static readonly int[] BandFrequencies = { 32, 64, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 };

    public static bool IsEqualizerApoInstalled() => Directory.Exists(@"C:\Program Files\EqualizerAPO\");

    public void Apply(float[] bands, float boostDb = 0f)
    {
        var lines = BuildConfig(bands, boostDb);
        Write(lines);
    }

    public void ApplyPerEar(float[] leftBands, float[] rightBands, float boostDb = 0f)
    {
        var lines = BuildPerEarConfig(leftBands, rightBands, boostDb);
        Write(lines);
    }

    public void Bypass() => Write(BypassLines);

    /// <summary>
    /// Sets the microphone EQ, leaving the playback part of the config as it is. Null bands
    /// switch it off.
    /// </summary>
    public void ApplyMic(float[]? bands, float levelDb)
    {
        _micLines = bands == null ? Array.Empty<string>() : BuildMicConfig(bands, levelDb);
        Write(_playbackLines);
    }

    /// <summary>Remembers the microphone EQ without writing, for use before the first write.</summary>
    public void PrepareMic(float[]? bands, float levelDb) =>
        _micLines = bands == null ? Array.Empty<string>() : BuildMicConfig(bands, levelDb);

    /// <summary>Switches everything off, microphone included. For quitting.</summary>
    public void BypassAll()
    {
        _micLines = Array.Empty<string>();
        Write(BypassLines);
    }

    private static readonly string[] BypassLines = { "Preamp: 0 dB" };

    // config.txt holds both halves, so each write needs the other half as well.
    private string[] _playbackLines = BypassLines;
    private string[] _micLines      = Array.Empty<string>();

    /// <summary>
    /// "Stage: capture" is EqualizerAPO's own switch for "microphones only": what follows is
    /// skipped on every playback device, whatever it is called. It lasts to the end of the
    /// file, so this block has to be last. It applies to each microphone ticked in the
    /// Configurator, and needs no device list.
    ///
    /// Unlike playback there is no fixed 6 dB reduction, which would just make the user quiet.
    /// Only the curve's own peak is taken off.
    /// </summary>
    private static string[] BuildMicConfig(float[] bands, float levelDb)
    {
        double level  = Math.Clamp(levelDb, MicMinLevelDb, MicMaxLevelDb);
        double preamp = level - Math.Ceiling(Math.Max(0, EqHeadroom.PeakDb(bands)) * 10 - 1e-6) / 10;

        var lines = new List<string> { "Stage: capture", Inv($"Preamp: {preamp:+0.#;-0.#;0} dB") };
        for (int i = 0; i < bands.Length && i < BandFrequencies.Length; i++)
        {
            float gain = Math.Clamp(bands[i], -12f, 12f);
            lines.Add(Inv($"Filter {i + 1}: ON PK Fc {BandFrequencies[i]} Hz Gain {gain:F1} dB Q 1.41"));
        }
        return lines.ToArray();
    }

    public const float MicMinLevelDb = -12f;
    public const float MicMaxLevelDb = 20f;

    private string[] BuildPerEarConfig(float[] left, float[] right, float boostDb = 0f)
    {
        float preamp = EqHeadroom.PreampDb(left, right) + Math.Clamp(boostDb, 0f, 20f);
        var lines = new List<string>();

        AddRenderDeviceScope(lines);
        lines.Add(Inv($"Preamp: {preamp:+0.#;-0.#;0} dB"));

        lines.Add("Channel: L");
        for (int i = 0; i < left.Length && i < BandFrequencies.Length; i++)
        {
            float gain = Math.Clamp(left[i], -12f, 12f);
            lines.Add(Inv($"Filter {i + 1}: ON PK Fc {BandFrequencies[i]} Hz Gain {gain:F1} dB Q 1.41"));
        }

        lines.Add("Channel: R");
        for (int i = 0; i < right.Length && i < BandFrequencies.Length; i++)
        {
            float gain = Math.Clamp(right[i], -12f, 12f);
            lines.Add(Inv($"Filter {i + 1}: ON PK Fc {BandFrequencies[i]} Hz Gain {gain:F1} dB Q 1.41"));
        }

        lines.Add("Channel: ALL");
        ResetDeviceScope(lines);
        return lines.ToArray();
    }

    private string[] BuildConfig(float[] bands, float boostDb = 0f)
    {
        float preamp = EqHeadroom.PreampDb(bands) + Math.Clamp(boostDb, 0f, 20f);
        var lines = new List<string>();

        AddRenderDeviceScope(lines);
        lines.Add(Inv($"Preamp: {preamp:+0.#;-0.#;0} dB"));

        for (int i = 0; i < bands.Length && i < BandFrequencies.Length; i++)
        {
            float gain = Math.Clamp(bands[i], -12f, 12f);
            lines.Add(Inv($"Filter {i + 1}: ON PK Fc {BandFrequencies[i]} Hz Gain {gain:F1} dB Q 1.41"));
        }

        ResetDeviceScope(lines);
        return lines.ToArray();
    }

    /// <summary>
    /// Scopes everything that follows to playback devices only.
    ///
    /// Without it EqualizerAPO applies config.txt to *every* device it is installed on, capture
    /// devices included — so a user who ticks a microphone in the Configurator gets the playback
    /// EQ applied to their own voice (a preset with a +7 dB 4 kHz footstep boost puts that boost
    /// on everything they say).
    ///
    /// Syntax per EqualizerAPO's configuration reference: patterns are separated by ';', and
    /// within a pattern every space-separated word must appear in that device's
    /// "DeviceName ConnectionName GUID" string. Every *active* render device is listed rather
    /// than just the current default, so switching headphones does not silently kill the EQ.
    /// </summary>
    private static void AddRenderDeviceScope(List<string> lines)
    {
        string? scope = RenderDeviceScopeLine();
        if (scope != null) lines.Add(scope);
    }

    /// <summary>Puts the scope back to everything, so anything appended or included after this
    /// config is not silently constrained to our device list.</summary>
    private static void ResetDeviceScope(List<string> lines)
    {
        if (lines.Any(l => l.StartsWith("Device:", StringComparison.Ordinal)))
            lines.Add("Device: all");
    }

    // Enumerating endpoints costs ~400ms on real hardware, and this runs on the UI thread for
    // every EQ apply — every preset click and every slider move. Uncached, that froze the app
    // for half a second per change. The device list almost never changes, so it is computed
    // once, reused, and refreshed off-thread when stale or when something signals a change.
    private static readonly TimeSpan ScopeCacheTtl = TimeSpan.FromSeconds(30);
    private static string?  _cachedScopeLine;
    private static DateTime _scopeCachedAt = DateTime.MinValue;
    private static int      _scopeRefreshing;   // 0/1, guards against piling up refreshes

    /// <summary>Drops the cached device list so the next write re-reads it. Called when
    /// something has already observed a device change, so the 30s TTL is not the only path.</summary>
    public static void InvalidateDeviceScopeCache() => _scopeCachedAt = DateTime.MinValue;

    /// <summary>Re-reads the device list now. Slow (~400 ms), so call it off the UI thread.</summary>
    public static void RefreshDeviceScope()
    {
        _cachedScopeLine = ComputeRenderDeviceScopeLine();
        _scopeCachedAt   = DateTime.UtcNow;
    }

    private static string? RenderDeviceScopeLine()
    {
        if (!OperatingSystem.IsWindows()) return null;

        // First use has to be correct before anything is written, so pay the cost here rather
        // than writing one unscoped config (which is exactly the microphone bug) while a
        // background read completes.
        if (_scopeCachedAt == DateTime.MinValue)
        {
            _cachedScopeLine = ComputeRenderDeviceScopeLine();
            _scopeCachedAt   = DateTime.UtcNow;
            return _cachedScopeLine;
        }

        if (DateTime.UtcNow - _scopeCachedAt > ScopeCacheTtl &&
            Interlocked.CompareExchange(ref _scopeRefreshing, 1, 0) == 0)
        {
            // Serve the cached value now; fold the new one in whenever it arrives.
            Task.Run(() =>
            {
                try
                {
                    _cachedScopeLine = ComputeRenderDeviceScopeLine();
                    _scopeCachedAt   = DateTime.UtcNow;
                }
                finally { Volatile.Write(ref _scopeRefreshing, 0); }
            });
        }

        return _cachedScopeLine;
    }

    private static string? ComputeRenderDeviceScopeLine()
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            var patterns = new List<string>();

            // A headset can give its speakers and its microphone the same name, and then the
            // playback EQ lands on the voice.
            var microphones = new List<string>();
            foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
                using (device) microphones.Add(DevicePattern(device));

            foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                using (device)
                {
                    string pattern = Disambiguate(DevicePattern(device), device.ID, microphones);
                    if (pattern.Length > 0 && !patterns.Contains(pattern)) patterns.Add(pattern);
                }
            }

            return patterns.Count == 0 ? null : "Device: " + string.Join("; ", patterns);
        }
        catch (Exception ex)
        {
            // Deliberately fall back to an unscoped config: that is the old behaviour, which is
            // wrong for microphones but still works for playback. Writing a Device: line built
            // from a failed enumeration would be worse — a pattern matching nothing disables the
            // EQ on every device with no visible error.
            Logger.Log($"Could not enumerate render devices for Device: scoping: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Adds the endpoint's GUID to a playback pattern that would also match a microphone.
    /// EqualizerAPO matches case-insensitively on substrings of each word, and compares words
    /// containing '{' with the GUID as well (DeviceFilterFactory::matchDevice).
    /// </summary>
    internal static string Disambiguate(string pattern, string deviceId, IEnumerable<string> microphones)
    {
        string[] words = pattern.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool alsoMatchesMic = words.Length > 0 && microphones.Any(m =>
            words.All(w => m.Contains(w, StringComparison.OrdinalIgnoreCase)));

        int brace = deviceId.LastIndexOf('{');
        return alsoMatchesMic && brace >= 0 ? $"{pattern} {deviceId[brace..]}" : pattern;
    }

    /// <summary>
    /// Builds a match pattern from a device's name and connection name. FriendlyName is
    /// "ConnectionName (DeviceName)", and the brackets must not survive into the pattern —
    /// EqualizerAPO matches against "DeviceName ConnectionName GUID", which contains no
    /// brackets, so a word like "(Arctis" would never match.
    /// </summary>
    private static string DevicePattern(MMDevice device)
    {
        string deviceName = (device.DeviceFriendlyName ?? string.Empty).Trim();
        string friendly   = (device.FriendlyName ?? string.Empty).Trim();

        string suffix     = $" ({deviceName})";
        string connection = deviceName.Length > 0 && friendly.EndsWith(suffix, StringComparison.Ordinal)
            ? friendly[..^suffix.Length]
            : string.Empty;   // unexpected format — device name alone still matches, just less narrowly

        string pattern = connection.Length > 0 ? $"{deviceName} {connection}" : deviceName;

        // ';' would read as a pattern separator, and stray brackets cannot match (see above).
        pattern = pattern.Replace(';', ' ').Replace("(", "").Replace(")", "");
        return string.Join(' ', pattern.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    /// Writes config.txt, retrying once, and throws if it cannot.
    ///
    /// There is deliberately no fallback. There used to be one: write the config to
    /// %AppData% and drop an Include file beside config.txt. But EqualizerAPO reads only
    /// config.txt and what config.txt itself includes, and nothing ever added that Include —
    /// it could not have, since writing config.txt is exactly what had just failed. The
    /// fallback reported success regardless, so every apply and bypass silently did nothing
    /// and none of the callers' error handling ever ran. If config.txt cannot be written the
    /// EQ has not changed, and the caller needs to know.
    /// </summary>
    private void Write(string[] playbackLines)
    {
        _playbackLines = playbackLines;
        string[] lines = playbackLines.Concat(_micLines).ToArray();

        if (TryWrite(lines, out _))
            return;

        // Retry once after 200ms — a transient lock (an editor, an AV scan) usually clears
        Thread.Sleep(200);
        if (TryWrite(lines, out var error))
            return;

        throw new InvalidOperationException($"Could not write config.txt: {error!.Message}", error);
    }

    private bool TryWrite(string[] lines, out Exception? error)
    {
        try
        {
            File.WriteAllLines(ConfigPath, lines);
            error = null;
            return true;
        }
        catch (Exception ex)
        {
            Logger.Log($"Config write failed ({ConfigPath}): {ex.Message}");
            error = ex;
            return false;
        }
    }
}
