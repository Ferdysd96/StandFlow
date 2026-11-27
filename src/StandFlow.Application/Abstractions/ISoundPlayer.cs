namespace StandFlow.Application.Abstractions;

public enum SoundCue { Transition, Reminder, Goal }

/// <summary>Reproduce un aviso sonoro. No debe bloquear: inicia la reproducción y retorna.</summary>
public interface ISoundPlayer
{
    /// <param name="volume">0–100.</param>
    void Play(SoundCue cue, int volume);
}
