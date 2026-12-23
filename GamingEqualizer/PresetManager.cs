using System.IO;
using GamingEqualizer.Models;
using Newtonsoft.Json;

namespace GamingEqualizer;

/// <summary>
/// Loads the built-in presets shipped beside the exe and the user's own from %AppData%.
///
/// The two are kept apart because the uninstaller removes the install folder outright: up to
/// 3.0.4 custom presets were written there and went with it. A user preset with the same name
/// as a built-in replaces it in the list; deleting the user's copy brings the built-in back.
/// </summary>
public class PresetManager
{
    // Files the installer ships. Anything else found in the install folder is the user's.
    private readonly HashSet<string> _builtInNames;

    private static readonly string[] HeadphonePresets =
        { "Flat", "FPS", "RPG", "Cinematic", "Music", "PUBG", "Bass Boost" };
    private static readonly string[] MicPresets =
        { "Flat", "Clear Voice", "Less Rumble", "Warm", "Broadcast" };

    private readonly string _builtInDir;
    private readonly string _userDir;

    // Preset name -> file. A file is not always named after the preset inside it, so
    // deleting by "{name}.json" could miss.
    private readonly Dictionary<string, string> _userFiles = new(StringComparer.OrdinalIgnoreCase);

    public List<Preset> Presets { get; } = new();

    public PresetManager() : this("Presets", HeadphonePresets) { }

    /// <summary>The microphone's presets: separate folders, so neither side lists the other's.</summary>
    public static PresetManager ForMicrophone() => new("MicPresets", MicPresets);

    private PresetManager(string folder, IEnumerable<string> builtInNames) : this(
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, folder),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "GamingEqualizer", folder),
        builtInNames)
    { }

    internal PresetManager(string builtInDir, string userDir, IEnumerable<string> builtInNames)
    {
        _builtInDir   = builtInDir;
        _userDir      = userDir;
        _builtInNames = new HashSet<string>(builtInNames, StringComparer.OrdinalIgnoreCase);
    }

    public void Load()
    {
        MigrateUserPresets();

        Presets.Clear();
        _userFiles.Clear();

        var byName = new Dictionary<string, Preset>(StringComparer.OrdinalIgnoreCase);

        foreach (var (file, preset) in ReadDir(_builtInDir))
        {
            byName[preset.Name] = preset;

            // Only here if migration could not move it; still the user's, so still deletable.
            if (!IsBuiltInFile(file)) _userFiles[preset.Name] = file;
        }

        foreach (var (file, preset) in ReadDir(_userDir))
        {
            byName[preset.Name]     = preset;
            _userFiles[preset.Name] = file;
        }

        // One alphabetical list, as when everything lived in a single folder: the 1..9
        // hotkeys follow this order, so grouping by origin would renumber them.
        Presets.AddRange(byName.Values.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase));

        // Ensure Flat exists as fallback
        if (!byName.ContainsKey("Flat"))
            Presets.Add(new Preset { Name = "Flat", Bands = new float[10] });
    }

    public Preset? Get(string name) =>
        Presets.FirstOrDefault(p => p.Name == name) ?? Presets.FirstOrDefault(p => p.Name == "Flat");

    /// <summary>True if the preset exists. <see cref="Get"/> cannot tell: it falls back to Flat.</summary>
    public bool Exists(string name) => Presets.Any(p => p.Name == name);

    /// <summary>True if the preset is the user's own, and so can be deleted.</summary>
    public bool IsUserPreset(string name) => _userFiles.ContainsKey(name);

    /// <summary>Writes a preset to the user's folder and reloads. Throws if it cannot.</summary>
    public void Save(Preset preset)
    {
        Directory.CreateDirectory(_userDir);
        string path = _userFiles.TryGetValue(preset.Name, out var existing)
            ? existing
            : Path.Combine(_userDir, $"{preset.Name}.json");
        File.WriteAllText(path, JsonConvert.SerializeObject(preset, Formatting.Indented));
        Load();
    }

    /// <summary>Deletes a user preset and reloads. Throws if it cannot.</summary>
    public void Delete(string name)
    {
        if (!_userFiles.TryGetValue(name, out var path)) return;
        File.Delete(path);
        Load();
    }

    private bool IsBuiltInFile(string file) =>
        _builtInNames.Contains(Path.GetFileNameWithoutExtension(file));

    /// <summary>Moves custom presets saved by 3.0.4 and earlier out of the install folder.</summary>
    private void MigrateUserPresets()
    {
        if (!Directory.Exists(_builtInDir)) return;

        foreach (var file in Directory.GetFiles(_builtInDir, "*.json").Where(f => !IsBuiltInFile(f)))
        {
            try
            {
                Directory.CreateDirectory(_userDir);
                string dest = Path.Combine(_userDir, Path.GetFileName(file));
                if (File.Exists(dest)) continue;   // never overwrite the newer location
                File.Move(file, dest);
            }
            catch (Exception ex)
            {
                Logger.Log($"Failed to move preset '{file}' to '{_userDir}': {ex.Message}");
            }
        }
    }

    private static IEnumerable<(string File, Preset Preset)> ReadDir(string dir)
    {
        if (!Directory.Exists(dir)) yield break;

        foreach (var file in Directory.GetFiles(dir, "*.json"))
        {
            Preset? preset = null;
            try
            {
                preset = JsonConvert.DeserializeObject<Preset>(File.ReadAllText(file));
            }
            catch (Exception ex)
            {
                Logger.Log($"Failed to load preset '{file}': {ex.Message}");
            }

            if (preset == null) continue;
            if (preset.Bands?.Length != 10)
            {
                Logger.Log($"Skipped preset '{file}': it does not have 10 bands.");
                continue;
            }
            if (string.IsNullOrWhiteSpace(preset.Name))
                preset.Name = Path.GetFileNameWithoutExtension(file);

            yield return (file, preset);
        }
    }
}
