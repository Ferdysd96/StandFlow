namespace StandFlow.Domain.Entities;

public class UserSettings
{
    public int Id { get; set; } = 1;
    public Guid ActiveProfileId { get; set; }
    public DayOfWeekFlags WorkDays { get; set; } =
        DayOfWeekFlags.Monday | DayOfWeekFlags.Tuesday | DayOfWeekFlags.Wednesday |
        DayOfWeekFlags.Thursday | DayOfWeekFlags.Friday;
    public TimeOnly WorkStart { get; set; } = new(9, 0);
    public TimeOnly WorkEnd { get; set; } = new(18, 0);
    public int DailyStandingGoalMinutes { get; set; } = 120;
    public int DailyMovementGoalMinutes { get; set; }
    public TransitionMode TransitionMode { get; set; } = TransitionMode.ManualConfirm;
    public AppTheme Theme { get; set; } = AppTheme.System;
    public bool SoundEnabled { get; set; } = true;
    public int SoundVolume { get; set; } = 70;
    public int EarlyReminderMinutes { get; set; } = 1;
    public int SnoozeMinutes { get; set; } = 5;
    public bool IdleAutoPause { get; set; } = true;
    public int IdleThresholdMinutes { get; set; } = 5;
    public bool PauseOnLock { get; set; } = true;
    public bool StartWithWindows { get; set; } = true;
    public bool MinimizeToTrayOnClose { get; set; } = true;
    public bool NotifyOutsideWorkHours { get; set; }
    /// <summary>Nombre del saludo; vacío = usar el del usuario de Windows.</summary>
    public string DisplayName { get; set; } = "";

    /// <summary>Idioma de la interfaz: vacío = idioma de Windows, o un código soportado (en, de, es, fr, pt-BR).</summary>
    public string Language { get; set; } = "";
}
