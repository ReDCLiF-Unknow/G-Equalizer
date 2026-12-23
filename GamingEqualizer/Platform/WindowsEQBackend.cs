namespace GamingEqualizer.Platform;

public class WindowsEQBackend : IEQBackend
{
    private readonly EQConfigWriter _writer = new();

    public bool IsAvailable => EQConfigWriter.IsEqualizerApoInstalled();

    // Nothing to write to without EqualizerAPO. Writing anyway used to create its folder, after
    // which IsAvailable reported it as installed.
    public void Apply(float[] bands, float boostDb)
    {
        if (IsAvailable) _writer.Apply(bands, boostDb);
    }

    public void ApplyPerEar(float[] left, float[] right, float boostDb)
    {
        if (IsAvailable) _writer.ApplyPerEar(left, right, boostDb);
    }

    public void Bypass()
    {
        if (IsAvailable) _writer.Bypass();
    }

    public bool SupportsMic => true;

    public void ApplyMic(float[]? bands, float levelDb)
    {
        if (IsAvailable) _writer.ApplyMic(bands, levelDb);
    }

    public void PrepareMic(float[]? bands, float levelDb) => _writer.PrepareMic(bands, levelDb);

    public void BypassAll()
    {
        if (IsAvailable) _writer.BypassAll();
    }
}
