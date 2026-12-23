using Newtonsoft.Json;

namespace GamingEqualizer.Models;

public class AppSettings
{
    public float[] BandGains { get; set; } = new float[10];
    public bool EqEnabled { get; set; } = true;
    public string ActivePreset { get; set; } = "Flat";
    public bool LaunchWithWindows { get; set; } = false;
    public string DefaultPreset { get; set; } = "Flat";
    public float[]? LastCalibration { get; set; }        // kept for backward compat (average)
    public float[]? LastCalibrationLeft  { get; set; }
    public float[]? LastCalibrationRight { get; set; }

    /// <summary>Which version of the calibration maths produced the results above. Version 1
    /// (3.0.4 and earlier, not recorded) was inverted: it cut what the user heard worst.</summary>
    public const int CurrentCalibrationVersion = 2;
    public int  CalibrationVersion     { get; set; } = 0;
    /// <summary>Old results were discarded and the user has not been told yet.</summary>
    public bool CalibrationResetNotice { get; set; } = false;

    public bool HasCompletedOnboarding { get; set; } = false;
    public float BoostDb { get; set; } = 0f;
    public bool BoostEnabled { get; set; } = false;
    // 0 = Gradient, 1 = Solid, 2 = Peak Glow
    public int VizColorMode { get; set; } = 0;
    // Frequency-response panel driven by real audio instead of the EQ curve.
    // Mutually exclusive; at most one is ever true.
    public bool VizLiveMode { get; set; } = false;
    public bool VizBeatMode { get; set; } = false;
    public bool AutoPresetEnabled { get; set; } = false;

    // Microphone EQ. Off until the user asks for it: it changes how others hear them.
    public bool    MicEnabled      { get; set; } = false;
    public float[] MicBandGains    { get; set; } = new float[10];
    public string  MicActivePreset { get; set; } = "Flat";
    public float   MicLevelDb      { get; set; } = 0f;
    public double WindowWidth { get; set; } = 820;
    public double WindowHeight { get; set; } = 610;

    // Presets the user has hidden from the chip row. Hiding also removes them from
    // the cycle order and renumbers the 1..9 selection hotkeys, so the numbers keep
    // matching what is on screen.
    public List<string> HiddenPresets { get; set; } = new();

    // Accent: a named hue from ThemeColors.Palette plus a tone index into
    // ThemeColors.Tones. Everything accent-coloured is derived from the pair.
    public string AccentColor { get; set; } = ThemeColors.DefaultColor;
    public int    AccentTone  { get; set; } = ThemeColors.DefaultTone;

    // Global hotkeys, stored as text ("Ctrl+Alt+E") — see Hotkey.TryParse.
    public string HotkeyToggle { get; set; } = "Ctrl+Alt+E";
    public string HotkeyCycle  { get; set; } = "Ctrl+Alt+P";
    // Modifiers only; combined with 1..9 to jump straight to the nth preset.
    public string HotkeyPresetModifiers { get; set; } = "Ctrl+Alt";
    // Replace, or Json.NET adds the saved entries to the defaults below and any default the
    // user removed comes back on the next start.
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public Dictionary<string, string> ProcessPresetMap { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["cs2.exe"]                        = "FPS",
        ["r5apex.exe"]                     = "FPS",
        ["VALORANT-Win64-Shipping.exe"]    = "FPS",
        ["RainbowSix.exe"]                 = "FPS",
        ["TslGame.exe"]                    = "PUBG",
        ["Spotify.exe"]                    = "Music",
    };

    private static readonly string SettingsDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GamingEqualizer");
    private static readonly string SettingsPath = Path.Combine(SettingsDir, "AppSettings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json     = File.ReadAllText(SettingsPath);
                var settings = JsonConvert.DeserializeObject<AppSettings>(json) ?? new AppSettings();
                // Re-apply OrdinalIgnoreCase comparer lost during JSON deserialization
                settings.ProcessPresetMap = new Dictionary<string, string>(
                    settings.ProcessPresetMap, StringComparer.OrdinalIgnoreCase);
                settings.DiscardInvertedCalibration();
                return settings;
            }
        }
        catch (Exception ex)
        {
            Logger.Log($"Failed to load AppSettings: {ex.Message}");
        }
        return new AppSettings();
    }

    private void DiscardInvertedCalibration()
    {
        if (CalibrationVersion >= CurrentCalibrationVersion) return;
        if (LastCalibration == null && LastCalibrationLeft == null && LastCalibrationRight == null) return;

        // Applying a calibration also put its curve on the sliders. Clear that too, unless the
        // user has since moved a slider or picked a preset.
        if (ActivePreset == "" && LastCalibration != null && BandGains.SequenceEqual(LastCalibration))
        {
            BandGains    = new float[10];
            ActivePreset = "Flat";
        }

        LastCalibration = LastCalibrationLeft = LastCalibrationRight = null;
        CalibrationResetNotice = true;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(SettingsDir);
            var json = JsonConvert.SerializeObject(this, Formatting.Indented);
            File.WriteAllText(SettingsPath, json);
        }
        catch (Exception ex)
        {
            Logger.Log($"Failed to save AppSettings: {ex.Message}");
        }
    }
}
