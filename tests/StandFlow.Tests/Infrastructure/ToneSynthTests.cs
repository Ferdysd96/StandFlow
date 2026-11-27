using System.Text;
using StandFlow.Application.Abstractions;
using StandFlow.Infrastructure.Platform;

namespace StandFlow.Tests.Infrastructure;

public class ToneSynthTests
{
    [Theory]
    [InlineData(SoundCue.Transition)]
    [InlineData(SoundCue.Reminder)]
    [InlineData(SoundCue.Goal)]
    public void tone_volume_zero_is_silent(SoundCue cue)
    {
        var wav = ToneSynth.CreateWav(cue, 0);
        Assert.True(wav.Length > 44);
        Assert.All(wav.Skip(44), b => Assert.Equal(0, b));
    }

    [Theory]
    [InlineData(SoundCue.Transition, 2 * 150)]
    [InlineData(SoundCue.Reminder, 120)]
    [InlineData(SoundCue.Goal, 3 * 140)]
    public void tone_header_is_RIFF_WAVE(SoundCue cue, int ms)
    {
        var wav = ToneSynth.CreateWav(cue, 70);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal("WAVE", Encoding.ASCII.GetString(wav, 8, 4));
        var samples = 44100 * ms / 1000;
        Assert.Equal(44 + samples * 2, wav.Length);
        Assert.Equal(wav.Length - 8, BitConverter.ToInt32(wav, 4));
        Assert.Contains(wav.Skip(44), b => b != 0);
    }
}
