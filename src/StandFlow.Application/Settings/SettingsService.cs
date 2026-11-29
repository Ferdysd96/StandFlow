using Microsoft.Extensions.Logging;

using StandFlow.Application.Abstractions;
using StandFlow.Application.Localization;
using StandFlow.Application.Resources;
using StandFlow.Application.Sessions;
using StandFlow.Domain;
using StandFlow.Domain.Entities;

namespace StandFlow.Application.Settings;

/// <summary>Lectura y guardado de la configuración con validación; aplica inicio con Windows y sesión.</summary>
public sealed class SettingsService(
    ISettingsRepository settings,
    IProfileRepository profiles,
    IAutoStartService autoStart,
    SessionService session,
    SettingsGate gate,
    ILogger<SettingsService> logger)
{
    public event EventHandler<UserSettings>? Changed
    {
        add => gate.Changed += value;
        remove => gate.Changed -= value;
    }

    /// <summary>
    /// Configuración guardada. "Iniciar con Windows" refleja el estado real del registro (la fuente de verdad: el
    /// usuario pudo quitar la entrada desde Windows o la instalación pudo no crearla), no el valor guardado.
    /// </summary>
    public async Task<UserSettings> GetAsync()
    {
        var stored = Copy(await settings.GetAsync());
        if (TryReadAutoStart() is { } actual) stored.StartWithWindows = actual;
        return stored;
    }

    public async Task SaveAsync(UserSettings s)
    {
        Validate(s);
        UserSettings saved;
        await gate.Semaphore.WaitAsync();
        try
        {
            var stored = await settings.GetAsync();
            var profile = await profiles.GetAsync(stored.ActiveProfileId)
                ?? throw new ValidationException(Messages.ProfileActiveSettingsMissing);
            // El cambio de perfil es responsabilidad exclusiva de ProfileService.
            saved = Copy(s);
            saved.ActiveProfileId = stored.ActiveProfileId;
            saved.DisplayName = s.DisplayName.Trim();
            saved.Language = LocalizationService.Normalize(s.Language);
            // Se guarda (y se anuncia) lo que el registro realmente quedó haciendo.
            saved.StartWithWindows = ApplyAutoStart(s.StartWithWindows);
            await settings.SaveAsync(saved);
            await session.ApplySettingsAsync(Copy(saved), profile.ToDurations());
        }
        finally { gate.Semaphore.Release(); }
        gate.Raise(this, Copy(saved));
    }

    /// <summary>Estado actual de la entrada de inicio con Windows, o null si no se pudo leer.</summary>
    private bool? TryReadAutoStart()
    {
        try { return autoStart.IsEnabled(); }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo leer el inicio con Windows.");
            return null;
        }
    }

    /// <summary>
    /// Deja el registro como pide el usuario, tocándolo solo si difiere: guardar otro ajuste no debe reactivar un
    /// inicio con Windows que ya está desactivado. Devuelve el estado que debe guardarse: lo pedido si se aplicó
    /// (o no se pudo leer el estado previo) y, si el cambio falló, el estado previo conocido.
    /// </summary>
    private bool ApplyAutoStart(bool desired)
    {
        var actual = TryReadAutoStart();
        if (actual == desired) return desired;

        try
        {
            autoStart.SetEnabled(desired);
            return desired;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo cambiar el inicio con Windows.");
            return actual ?? desired;
        }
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
        DisplayName = s.DisplayName,
        Language = s.Language,
    };

    private static void Validate(UserSettings s)
    {
        var errors = new List<string>();
        if (s.SoundVolume is < 0 or > 100) errors.Add(Messages.SettingsVolumeRange);
        if (s.EarlyReminderMinutes is < 0 or > 10) errors.Add(Messages.SettingsEarlyReminderRange);
        if (s.SnoozeMinutes is < 1 or > 60) errors.Add(Messages.SettingsSnoozeRange);
        if (s.IdleThresholdMinutes is < 1 or > 60) errors.Add(Messages.SettingsIdleRange);
        if (s.DailyStandingGoalMinutes is < 0 or > 600) errors.Add(Messages.SettingsStandingGoalRange);
        if (s.DailyMovementGoalMinutes is < 0 or > 600) errors.Add(Messages.SettingsMovementGoalRange);
        if (!Enum.IsDefined(s.TransitionMode)) errors.Add(Messages.SettingsInvalidTransition);
        if (!Enum.IsDefined(s.Theme)) errors.Add(Messages.SettingsInvalidTheme);
        if (s.WorkEnd <= s.WorkStart) errors.Add(Messages.SettingsInvalidHours);
        if (s.WorkDays == DayOfWeekFlags.None) errors.Add(Messages.SettingsNoWorkDays);
        if (s.DisplayName.Trim().Length > GreetingName.MaxLength)
            errors.Add(Messages.Format(Messages.SettingsNameTooLongFormat, GreetingName.MaxLength));
        if (errors.Count > 0) throw new ValidationException(errors);
    }
}
