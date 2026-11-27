using StandFlow.Application.Abstractions;
using StandFlow.Application.Sessions;
using StandFlow.Domain;
using StandFlow.Domain.Entities;

namespace StandFlow.Application.Settings;

/// <summary>Lectura y guardado de la configuración con validación; aplica inicio con Windows y sesión.</summary>
public sealed class SettingsService(
    ISettingsRepository settings,
    IProfileRepository profiles,
    IAutoStartService autoStart,
    SessionService session)
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public event EventHandler<UserSettings>? Changed;

    public Task<UserSettings> GetAsync() => settings.GetAsync();

    public async Task SaveAsync(UserSettings s)
    {
        Validate(s);
        UserSettings saved;
        await _gate.WaitAsync();
        try
        {
            var profile = await profiles.GetAsync(s.ActiveProfileId)
                ?? throw new ValidationException("El perfil activo no existe.");
            saved = Copy(s);
            await settings.SaveAsync(saved);
            autoStart.SetEnabled(s.StartWithWindows);
            await session.ApplySettingsAsync(Copy(s), profile.ToDurations());
        }
        finally { _gate.Release(); }
        Changed?.Invoke(this, Copy(saved));
    }

    internal static UserSettings Copy(UserSettings s) => new()
    {
        Id = s.Id,
        ActiveProfileId = s.ActiveProfileId,
        WorkDays = s.WorkDays,
        WorkStart = s.WorkStart,
        WorkEnd = s.WorkEnd,
        DailyStandingGoalMinutes = s.DailyStandingGoalMinutes,
        DailyMovementGoalMinutes = s.DailyMovementGoalMinutes,
        TransitionMode = s.TransitionMode,
        Theme = s.Theme,
        SoundEnabled = s.SoundEnabled,
        SoundVolume = s.SoundVolume,
        EarlyReminderMinutes = s.EarlyReminderMinutes,
        SnoozeMinutes = s.SnoozeMinutes,
        IdleAutoPause = s.IdleAutoPause,
        IdleThresholdMinutes = s.IdleThresholdMinutes,
        PauseOnLock = s.PauseOnLock,
        StartWithWindows = s.StartWithWindows,
        MinimizeToTrayOnClose = s.MinimizeToTrayOnClose,
        NotifyOutsideWorkHours = s.NotifyOutsideWorkHours,
    };

    private static void Validate(UserSettings s)
    {
        var errors = new List<string>();
        if (s.SoundVolume is < 0 or > 100) errors.Add("El volumen debe estar entre 0 y 100.");
        if (s.EarlyReminderMinutes is < 0 or > 10) errors.Add("El recordatorio anticipado debe estar entre 0 y 10 minutos.");
        if (s.SnoozeMinutes is < 1 or > 60) errors.Add("El tiempo de posponer debe estar entre 1 y 60 minutos.");
        if (s.IdleThresholdMinutes is < 1 or > 60) errors.Add("El umbral de inactividad debe estar entre 1 y 60 minutos.");
        if (s.DailyStandingGoalMinutes is < 0 or > 600) errors.Add("El objetivo de tiempo de pie debe estar entre 0 y 600 minutos.");
        if (s.DailyMovementGoalMinutes is < 0 or > 600) errors.Add("El objetivo de movimiento debe estar entre 0 y 600 minutos.");
        if (s.WorkEnd <= s.WorkStart) errors.Add("La hora de fin de jornada debe ser posterior a la de inicio.");
        if (s.WorkDays == DayOfWeekFlags.None) errors.Add("Selecciona al menos un día laboral.");
        if (errors.Count > 0) throw new ValidationException(errors);
    }
}
