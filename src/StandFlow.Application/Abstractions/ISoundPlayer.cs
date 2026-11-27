namespace StandFlow.Application.Abstractions;

public enum SoundCue { Transition, Reminder, Goal }

public interface ISoundPlayer
{
    /// <param name="volume">0–100.</param>
    void Play(SoundCue cue, int volume);
}
