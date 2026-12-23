namespace GamingEqualizer.Platform;

public interface IEQBackend
{
    bool IsAvailable { get; }
    void Apply(float[] bands, float boostDb);
    void ApplyPerEar(float[] left, float[] right, float boostDb);
    void Bypass();

    // Microphone EQ. Only EqualizerAPO can do it, so the defaults do nothing.
    bool SupportsMic => false;
    /// <summary>Null bands switch the microphone EQ off.</summary>
    void ApplyMic(float[]? bands, float levelDb) { }
    /// <summary>Sets the microphone EQ that the next write will include, without writing.</summary>
    void PrepareMic(float[]? bands, float levelDb) { }
    /// <summary>Playback and microphone both off.</summary>
    void BypassAll() => Bypass();
}
