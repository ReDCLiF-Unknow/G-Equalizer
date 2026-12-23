#pragma warning disable CA1416 // Windows-only; the microphone panel is hidden elsewhere

using System.Threading.Tasks;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace GamingEqualizer;

/// <summary>
/// Records the default microphone for a few seconds and plays it back, so the user can hear
/// what others hear. EqualizerAPO works inside Windows' own capture path, so the recording
/// already has the microphone EQ in it. Kept in memory only, never written to disk.
/// </summary>
public static class MicTest
{
    public const int Seconds = 5;

    /// <summary>Quieter than this throughout means muted or blocked, not a soft voice.</summary>
    private const float SilencePeak = 0.0005f;

    public static async Task<(byte[] Audio, WaveFormat Format)> RecordAsync(CancellationToken cancel)
    {
        using var capture = new WasapiCapture();
        var buffer  = new MemoryStream();
        var stopped = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);

        capture.DataAvailable    += (_, e) => buffer.Write(e.Buffer, 0, e.BytesRecorded);
        capture.RecordingStopped += (_, e) => stopped.TrySetResult(e.Exception);
        capture.StartRecording();

        // Ends early if the microphone is unplugged.
        try     { await Task.WhenAny(Task.Delay(TimeSpan.FromSeconds(Seconds), cancel), stopped.Task); }
        finally { capture.StopRecording(); }

        var error = await stopped.Task;
        cancel.ThrowIfCancellationRequested();
        if (error != null) throw error;
        return (buffer.ToArray(), capture.WaveFormat);
    }

    public static bool IsSilent(byte[] audio, WaveFormat format)
    {
        if (audio.Length == 0) return true;
        if (format.Encoding != WaveFormatEncoding.IeeeFloat) return false;   // cannot tell

        for (int i = 0; i + 4 <= audio.Length; i += 4)
            if (Math.Abs(BitConverter.ToSingle(audio, i)) > SilencePeak) return false;
        return true;
    }

    public static async Task PlayAsync(byte[] audio, WaveFormat format, CancellationToken cancel)
    {
        using var source = new RawSourceWaveStream(new MemoryStream(audio), format);
        using var output = new WaveOutEvent();
        var stopped = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);

        output.PlaybackStopped += (_, e) => stopped.TrySetResult(e.Exception);
        output.Init(source);
        output.Play();
        using (cancel.Register(output.Stop))
            if (await stopped.Task is { } error) throw error;
        cancel.ThrowIfCancellationRequested();
    }
}
