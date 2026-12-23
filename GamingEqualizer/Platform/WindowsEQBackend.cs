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
}
