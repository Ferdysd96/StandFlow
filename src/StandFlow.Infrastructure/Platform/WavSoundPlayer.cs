using System.Collections.Concurrent;
using System.Media;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using StandFlow.Application.Abstractions;

namespace StandFlow.Infrastructure.Platform;

/// <summary>SoundPlayer no controla el volumen: va incorporado en la amplitud del WAV (cache por cue y volumen).</summary>
public sealed class WavSoundPlayer(ILogger<WavSoundPlayer>? logger = null) : ISoundPlayer
{
    private readonly ILogger _log = (ILogger?)logger ?? NullLogger.Instance;
    private readonly ConcurrentDictionary<(SoundCue, int), byte[]> _cache = new();

    public void Play(SoundCue cue, int volume)
    {
        var v = Math.Clamp(volume, 0, 100);
        if (v == 0) return;
        _ = Task.Run(() =>
        {
            try
            {
                var wav = _cache.GetOrAdd((cue, v), k => ToneSynth.CreateWav(k.Item1, k.Item2));
                using var stream = new MemoryStream(wav, writable: false);
                using var player = new SoundPlayer(stream);
                player.PlaySync();
            }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "No se pudo reproducir el sonido {Cue}", cue);
            }
        });
    }
}
