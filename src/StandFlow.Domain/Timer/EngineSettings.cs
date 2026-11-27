namespace StandFlow.Domain.Timer;

/// <summary>Opciones del usuario que afectan al motor del temporizador.</summary>
public record EngineSettings(TransitionMode Mode, TimeSpan EarlyReminder, bool PauseOnLock, bool IdleAutoPause);
