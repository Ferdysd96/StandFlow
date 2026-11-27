using StandFlow.Application.Abstractions;

namespace StandFlow.Infrastructure.Platform;

/// <summary>Genera los avisos sonoros como WAV PCM 16-bit, 44.1 kHz, mono. La amplitud es volume/100.</summary>
public static class ToneSynth
{
    private const int SampleRate = 44100;
    private const int FadeMs = 10;

    private static (double Hz, int Ms)[] Notes(SoundCue cue) => cue switch
    {
        SoundCue.Transition => [(660, 150), (880, 150)],
        SoundCue.Reminder => [(880, 120)],
        SoundCue.Goal => [(523.25, 140), (659.25, 140), (783.99, 140)],
        _ => throw new ArgumentOutOfRangeException(nameof(cue)),
    };

    public static byte[] CreateWav(SoundCue cue, int volume)
    {
        var amplitude = Math.Clamp(volume, 0, 100) / 100.0;
        var samples = new List<short>();
        foreach (var (hz, ms) in Notes(cue))
        {
            var n = SampleRate * ms / 1000;
            var fade = SampleRate * FadeMs / 1000;
            for (var i = 0; i < n; i++)
            {
                var env = Math.Min(1.0, Math.Min((double)i / fade, (double)(n - 1 - i) / fade));
                var v = Math.Sin(2 * Math.PI * hz * i / SampleRate) * env * amplitude * short.MaxValue;
                samples.Add((short)Math.Round(v));
            }
        }

        var dataLen = samples.Count * 2;
        using var stream = new MemoryStream(44 + dataLen);
        using var w = new BinaryWriter(stream);
        w.Write("RIFF"u8);
        w.Write(36 + dataLen);
        w.Write("WAVE"u8);
        w.Write("fmt "u8);
        w.Write(16);
        w.Write((short)1);
        w.Write((short)1);
        w.Write(SampleRate);
        w.Write(SampleRate * 2);
        w.Write((short)2);
        w.Write((short)16);
        w.Write("data"u8);
        w.Write(dataLen);
        foreach (var s in samples) w.Write(s);
        w.Flush();
        return stream.ToArray();
    }
}
