using System.Threading.Tasks;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;

namespace GamingEqualizer;

/// <summary>
/// The microphone EQ. Self-contained on purpose: hotkeys, auto-switching, the tray and the mini
/// widget all act on the headphone EQ, and none of them may change how the user's voice sounds.
/// </summary>
public partial class MicPanel : UserControl
{
    private static readonly string[] Tooltips =
    {
        "32 Hz — Rumble: desk bumps, traffic. Not part of a voice",
        "64 Hz — Hum and handling noise",
        "125 Hz — Depth of low voices",
        "250 Hz — Warmth; too much sounds muffled",
        "500 Hz — Body; too much sounds boxy",
        "1 kHz — Core of the voice; too much sounds like a phone",
        "2 kHz — Intelligibility",
        "4 kHz — Clarity; too much sounds harsh",
        "8 kHz — Crispness, and hissing S sounds",
        "16 kHz — Air, and background hiss"
    };

    private readonly EqBandControl[] _bands = new EqBandControl[10];
    private readonly PresetManager   _presets = PresetManager.ForMicrophone();
    private readonly List<(string Name, ToggleButton Chip)> _chips = new();

    private AppSettings     _settings = new();
    private IEQBackend?     _backend;
    private Action<bool>?   _suspendPlaybackEq;
    private Action<string?>? _report;
    private bool            _loading;
    private CancellationTokenSource? _test;

    public MicPanel() => InitializeComponent();

    private Window Owner => (Window)TopLevel.GetTopLevel(this)!;

    /// <param name="suspendPlaybackEq">Turns the headphone EQ off and on again around playback of
    /// a test, so the user hears the microphone and not their headphone preset.</param>
    /// <param name="report">Shows an error, or clears it with null.</param>
    public void Attach(AppSettings settings, IEQBackend backend,
                       Action<bool> suspendPlaybackEq, Action<string?> report)
    {
        _settings          = settings;
        _backend           = backend;
        _suspendPlaybackEq = suspendPlaybackEq;
        _report            = report;

        _loading = true;
        for (int i = 0; i < 10; i++)
        {
            int idx = i;
            _bands[i] = new EqBandControl(i, Tooltips[i], gain => OnBandChanged(idx, gain));
            BandGrid.Children.Add(_bands[i]);
        }
        LevelSlider.Minimum = EQConfigWriter.MicMinLevelDb;
        LevelSlider.Maximum = EQConfigWriter.MicMaxLevelDb;
        LevelSlider.Value   = _settings.MicLevelDb;
        ShowLevel();

        _presets.Load();
        ShowBands();
        BuildChips();
        ShowState();
        _loading = false;
    }

    // ── Showing ──────────────────────────────────────────────────────────────

    public void OnShown()
    {
        CheckDevice();
        _ = ShowDeviceNameAsync();
    }

    public void OnHidden() => _test?.Cancel();

    public void RefreshAccent()
    {
        for (int i = 0; i < _bands.Length; i++) _bands[i]?.SetColor(ThemeColors.Band(i / 9.0));
    }

    private async Task ShowDeviceNameAsync()
    {
        string? name = await Task.Run(EqApoDiagnostics.DefaultMicrophoneName);   // slow on some drivers
        DeviceText.Text = name ?? "Microphone";
    }

    /// <summary>Says why the microphone EQ would have no effect, if it would not. Repeated by the
    /// main window's health timer while this panel is open.</summary>
    public void CheckDevice()
    {
        if (!OperatingSystem.IsWindows()) return;

        if (EqApoDiagnostics.DefaultCaptureEndpointGuid() == null)
            ShowNotice("No microphone found. Connect one and choose it in Windows sound settings.");
        else if (EqApoDiagnostics.GetMicStatus() == EqApoStatus.NotAttached)
            ShowNotice("EqualizerAPO is not active on your microphone, so this EQ will not change your voice. " +
                       "Open C:\\Program Files\\EqualizerAPO\\Configurator.exe, go to Capture devices, " +
                       "tick your microphone, then restart the PC.");
        else
            Notice.IsVisible = false;
    }

    private void ShowNotice(string text)
    {
        NoticeText.Text  = text;
        Notice.IsVisible = true;
    }

    private void ShowState()
    {
        bool on = _settings.MicEnabled;
        EnableButton.Content = on ? "■ DISABLE" : "▶ ENABLE";
        EnableButton.Theme   = (ControlTheme)this.FindResource(on ? "DangerButtonTheme" : "PrimaryButtonTheme")!;
        StateText.Text       = on ? "Mic EQ on — others hear you through it"
                                  : "Mic EQ off — others hear your microphone unchanged";
    }

    private void ShowLevel() => LevelText.Text = $"{_settings.MicLevelDb:+0;-0;0} dB";

    private void ShowBands()
    {
        bool was = _loading;
        _loading = true;
        for (int i = 0; i < 10; i++)
        {
            _bands[i].Slider.Value = _settings.MicBandGains[i];
            _bands[i].ShowGain(_settings.MicBandGains[i]);
        }
        _loading = was;
    }

    // ── Changing ─────────────────────────────────────────────────────────────

    private void OnBandChanged(int idx, float gain)
    {
        if (_loading) return;
        _settings.MicBandGains[idx] = gain;
        _settings.MicActivePreset   = "";
        _bands[idx].ShowGain(gain);
        MarkActiveChip();
        SaveAndApply();
    }

    private void Level_ValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (_loading) return;
        _settings.MicLevelDb = (float)LevelSlider.Value;
        ShowLevel();
        SaveAndApply();
    }

    private void Enable_Click(object? sender, RoutedEventArgs e)
    {
        _settings.MicEnabled = !_settings.MicEnabled;
        ShowState();
        _settings.Save();
        Apply();   // also when switching off, to take the EQ out of the config
    }

    private void SaveAndApply()
    {
        _settings.Save();
        if (_settings.MicEnabled) Apply();
    }

    public void Apply()
    {
        try
        {
            _backend?.ApplyMic(_settings.MicEnabled ? _settings.MicBandGains : null, _settings.MicLevelDb);
            _report?.Invoke(null);
        }
        catch (Exception ex) { _report?.Invoke($"Failed to apply the microphone EQ: {ex.Message}"); }
    }

    // ── Presets ──────────────────────────────────────────────────────────────

    private void BuildChips()
    {
        Chips.Children.Clear();
        _chips.Clear();
        foreach (var preset in _presets.Presets)
        {
            string name = preset.Name;
            var (chip, container) = PresetChip.Create(this, name,
                onClick:  () => Select(name),
                onDelete: _presets.IsUserPreset(name) ? () => Delete(name) : null);
            _chips.Add((name, chip));
            Chips.Children.Add(container);
        }
        MarkActiveChip();
    }

    private void MarkActiveChip()
    {
        foreach (var (name, chip) in _chips) chip.IsChecked = name == _settings.MicActivePreset;
    }

    private void Select(string name)
    {
        if (_presets.Get(name) is not { } preset) return;
        _settings.MicBandGains    = (float[])preset.Bands.Clone();
        _settings.MicActivePreset = preset.Name;
        ShowBands();
        MarkActiveChip();
        SaveAndApply();
    }

    private void Delete(string name)
    {
        try { _presets.Delete(name); }
        catch (Exception ex) { _report?.Invoke($"Failed to delete preset: {ex.Message}"); return; }

        BuildChips();
        if (_settings.MicActivePreset == name) Select(name);   // the built-in it replaced, or Flat
    }

    private void Add(string name, float[] bands)
    {
        _presets.Save(new Preset { Name = name, Bands = (float[])bands.Clone(), Kind = Preset.MicKind });
        BuildChips();
        Select(name);
    }

    private async Task<string?> AskNameAsync()
    {
        var dialog = new SavePresetDialog(_presets.Presets.Select(p => p.Name));
        return await dialog.ShowDialog<bool>(Owner) ? dialog.PresetName : null;
    }

    private async void Save_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (await AskNameAsync() is { } name) Add(name, _settings.MicBandGains);
        }
        catch (Exception ex) { _report?.Invoke($"Failed to save preset: {ex.Message}"); }
    }

    private static readonly FilePickerFileType JsonFiles = new("JSON preset") { Patterns = new[] { "*.json" } };

    private async void Export_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            string name = _settings.MicActivePreset == "" ? "My mic" : _settings.MicActivePreset;
            var file = await Owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title             = "Export Microphone Preset",
                SuggestedFileName = $"{name} (mic).json",
                FileTypeChoices   = new[] { JsonFiles }
            });
            if (file == null) return;

            var preset = new Preset { Name = name, Bands = _settings.MicBandGains, Kind = Preset.MicKind };
            File.WriteAllText(file.Path.LocalPath, JsonConvert.SerializeObject(preset, Formatting.Indented));
            await MsgBox.Info($"Microphone preset exported to:\n{file.Path.LocalPath}", "Exported", Owner);
        }
        catch (Exception ex) { await MsgBox.Info($"Export failed:\n{ex.Message}", "Error", Owner); }
    }

    private async void Import_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var files = await Owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title          = "Import Microphone Preset",
                AllowMultiple  = false,
                FileTypeFilter = new[] { JsonFiles }
            });
            if (files.Count == 0) return;
            await ImportFileAsync(files[0].Path.LocalPath);
        }
        catch (Exception ex) { await MsgBox.Info($"Import failed:\n{ex.Message}", "Error", Owner); }
    }

    internal async Task ImportFileAsync(string path)
    {
        var preset = Preset.FromFile(path);
        if (preset == null)
        {
            await MsgBox.Info("Invalid preset file — must have 10 band values.", "Import failed", Owner);
            return;
        }
        if (preset.Kind != Preset.MicKind)
        {
            await MsgBox.Info("This is a headphone preset. Import it under Settings instead.", "Import failed", Owner);
            return;
        }
        if (_presets.Presets.Any(p => p.Name.Equals(preset.Name, StringComparison.OrdinalIgnoreCase)) &&
            !await MsgBox.Confirm($"A microphone preset named '{preset.Name}' already exists. Overwrite?", "Conflict", Owner))
            return;

        Add(preset.Name, preset.Bands);
    }

    private async void CopyCode_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            string code = PresetShareCode.EncodeMic(_settings.MicBandGains);
            await Owner.Clipboard!.SetTextAsync(code);
            await MsgBox.Info($"Microphone share code copied to clipboard:\n\n{code}", "Share Code Copied", Owner);
        }
        catch (Exception ex) { await MsgBox.Info($"Could not copy the code:\n{ex.Message}", "Error", Owner); }
    }

    private async void PasteCode_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            string text = (await Owner.Clipboard!.TryGetTextAsync())?.Trim() ?? "";
            if (PresetShareCode.DecodeMic(text) is not { } bands)
            {
                await MsgBox.Info(PresetShareCode.Decode(text) != null
                    ? "This share code is for headphones. Paste it under Settings instead."
                    : "Clipboard does not contain a microphone share code.", "Paste Share Code", Owner);
                return;
            }
            if (await AskNameAsync() is { } name) Add(name, bands);
        }
        catch (Exception ex) { await MsgBox.Info($"Failed to add the preset:\n{ex.Message}", "Error", Owner); }
    }

    // ── Test recording ───────────────────────────────────────────────────────

    private async void Test_Click(object? sender, RoutedEventArgs e)
    {
        if (_test != null) { _test.Cancel(); return; }

        using var test = new CancellationTokenSource();
        _test = test;
        bool suspended = false;
        try
        {
            TestButton.Content = "■ Speak now…";
            var (audio, format) = await MicTest.RecordAsync(test.Token);

            if (MicTest.IsSilent(audio, format))
            {
                ShowNotice("Nothing was recorded. Check that your microphone is not muted, and that Windows " +
                           "allows desktop apps to use it (Settings → Privacy & security → Microphone).");
                return;
            }

            TestButton.Content = "■ Playing back…";
            _suspendPlaybackEq?.Invoke(true);
            suspended = true;
            await Task.Delay(300, test.Token);   // EqualizerAPO needs a moment to reload its config
            await MicTest.PlayAsync(audio, format, test.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Logger.Log($"Microphone test failed: {ex}");
            ShowNotice($"The microphone test failed: {ex.Message}");
        }
        finally
        {
            if (suspended) _suspendPlaybackEq?.Invoke(false);
            _test = null;
            TestButton.Content = "● Test mic";
        }
    }
}
