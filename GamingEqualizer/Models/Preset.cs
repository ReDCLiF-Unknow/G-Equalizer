namespace GamingEqualizer.Models;

public class Preset
{
    public string Name { get; set; } = "";
    public float[] Bands { get; set; } = new float[10];

    /// <summary>"mic" on microphone presets, left out on headphone ones. Stops a file from being
    /// imported on the wrong side.</summary>
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public string? Kind { get; set; }

    public const string MicKind = "mic";

    /// <summary>Reads an exported preset and makes its name safe to use as a file name. Null if it
    /// is not a valid preset.</summary>
    public static Preset? FromFile(string path)
    {
        var preset = JsonConvert.DeserializeObject<Preset>(File.ReadAllText(path));
        if (preset?.Bands?.Length != 10) return null;

        if (string.IsNullOrWhiteSpace(preset.Name))
            preset.Name = Path.GetFileNameWithoutExtension(path);
        foreach (char c in Path.GetInvalidFileNameChars())
            preset.Name = preset.Name.Replace(c, '_');
        return preset;
    }
}
