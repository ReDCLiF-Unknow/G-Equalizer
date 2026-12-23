namespace GamingEqualizer;

// Encodes/decodes a 10-band float[] as a compact base64 string for copy-paste sharing.
// Format: 10 × little-endian float32 (40 bytes) → URL-safe base64 (56 chars, no padding).
public static class PresetShareCode
{
    public static string Encode(float[] bands)
    {
        var bytes = new byte[bands.Length * 4];
        for (int i = 0; i < bands.Length; i++)
            BitConverter.GetBytes(bands[i]).CopyTo(bytes, i * 4);
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    // The ':' is not valid base64, so a microphone code pasted on the headphone side (or into
    // an older version) is rejected rather than quietly accepted.
    private const string MicPrefix = "mic:";

    public static string EncodeMic(float[] bands) => MicPrefix + Encode(bands);

    public static float[]? DecodeMic(string code)
    {
        code = code.Trim();
        return code.StartsWith(MicPrefix, StringComparison.OrdinalIgnoreCase)
            ? Decode(code[MicPrefix.Length..])
            : null;
    }

    public static float[]? Decode(string code)
    {
        try
        {
            string b64 = code.Trim().Replace('-', '+').Replace('_', '/');
            int pad = (4 - b64.Length % 4) % 4;
            b64 += new string('=', pad);
            var bytes = Convert.FromBase64String(b64);
            if (bytes.Length != 40) return null;
            var bands = new float[10];
            for (int i = 0; i < 10; i++)
                bands[i] = Math.Clamp(BitConverter.ToSingle(bytes, i * 4), -12f, 12f);
            return bands.Any(float.IsNaN) ? null : bands;   // Clamp lets NaN through
        }
        catch { return null; }
    }
}
