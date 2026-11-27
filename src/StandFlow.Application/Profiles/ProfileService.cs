using StandFlow.Application.Abstractions;
using StandFlow.Application.Sessions;
using StandFlow.Application.Settings;
using StandFlow.Domain.Entities;
using StandFlow.Domain.Timer;

namespace StandFlow.Application.Profiles;

/// <summary>Gestión de perfiles de rutina: CRUD con validación y aplicación del perfil activo a la sesión.</summary>
public sealed class ProfileService(
    IProfileRepository profiles,
    ISettingsRepository settings,
    SessionService session,
    SettingsGate gate)
{
    public const int MaxNameLength = 40;
    public const int MinMinutes = 1;
    public const int MaxMinutes = 240;

    private const string BuiltInMessage = "Los perfiles integrados no se pueden modificar; duplícalo para personalizarlo.";

    public event EventHandler? Changed;

    public Task<IReadOnlyList<RoutineProfile>> GetAllAsync() => profiles.GetAllAsync();

    public async Task<RoutineProfile> GetActiveAsync()
    {
        var s = await settings.GetAsync();
        return await profiles.GetAsync(s.ActiveProfileId)
            ?? throw new ValidationException("El perfil activo ya no existe.");
    }

    public async Task SetActiveAsync(Guid id)
    {
        UserSettings? applied = null;
        await RunAsync(async () =>
        {
            var profile = await profiles.GetAsync(id) ?? throw new ValidationException("El perfil no existe.");
            var s = await settings.GetAsync();
            s.ActiveProfileId = id;
            await settings.SaveAsync(s);
            await session.ApplySettingsAsync(SettingsService.Copy(s), profile.ToDurations());
            applied = SettingsService.Copy(s);
        });
        if (applied is not null) gate.Raise(this, applied);
    }

    public Task<RoutineProfile> CreateAsync(string name, RoutineDurations d) => RunAsync(async () =>
    {
        var profile = new RoutineProfile
        {
            Id = Guid.NewGuid(),
            Name = (name ?? "").Trim(),
            SittingMinutes = ToMinutes(d.Sitting),
            StandingMinutes = ToMinutes(d.Standing),
            MovementMinutes = ToMinutes(d.Movement),
            MovementEnabled = d.MovementEnabled,
            IsBuiltIn = false,
        };
        Validate(profile, await profiles.GetAllAsync());
        await profiles.AddAsync(profile);
        return profile;
    });

    public Task<RoutineProfile> DuplicateAsync(Guid id) => RunAsync(async () =>
    {
        var all = await profiles.GetAllAsync();
        var source = all.FirstOrDefault(p => p.Id == id) ?? throw new ValidationException("El perfil no existe.");
        var copy = new RoutineProfile
        {
            Id = Guid.NewGuid(),
            Name = NextCopyName(source.Name, all),
            SittingMinutes = source.SittingMinutes,
            StandingMinutes = source.StandingMinutes,
            MovementMinutes = source.MovementMinutes,
            MovementEnabled = source.MovementEnabled,
            IsBuiltIn = false,
        };
        await profiles.AddAsync(copy);
        return copy;
    });

    public Task UpdateAsync(RoutineProfile p) => RunAsync(async () =>
    {
        var all = await profiles.GetAllAsync();
        var existing = all.FirstOrDefault(x => x.Id == p.Id) ?? throw new ValidationException("El perfil no existe.");
        if (existing.IsBuiltIn) throw new ValidationException(BuiltInMessage);

        var updated = new RoutineProfile
        {
            Id = p.Id,
            Name = (p.Name ?? "").Trim(),
            SittingMinutes = p.SittingMinutes,
            StandingMinutes = p.StandingMinutes,
            MovementMinutes = p.MovementMinutes,
            MovementEnabled = p.MovementEnabled,
            IsBuiltIn = false,
        };
        Validate(updated, all);
        await profiles.UpdateAsync(updated);

        var s = await settings.GetAsync();
        if (s.ActiveProfileId == updated.Id)
            await session.ApplySettingsAsync(SettingsService.Copy(s), updated.ToDurations());
    });

    public Task DeleteAsync(Guid id) => RunAsync(async () =>
    {
        var existing = await profiles.GetAsync(id) ?? throw new ValidationException("El perfil no existe.");
        if (existing.IsBuiltIn) throw new ValidationException(BuiltInMessage);
        var s = await settings.GetAsync();
        if (s.ActiveProfileId == id) throw new ValidationException("No puedes eliminar el perfil activo.");
        await profiles.DeleteAsync(id);
    });

    private static int ToMinutes(TimeSpan t) => (int)Math.Round(t.TotalMinutes);

    private static string NextCopyName(string baseName, IReadOnlyList<RoutineProfile> all)
    {
        for (int n = 1; ; n++)
        {
            string suffix = n == 1 ? " (copia)" : $" (copia {n})";
            string trimmed = baseName.Length + suffix.Length > MaxNameLength
                ? baseName[..(MaxNameLength - suffix.Length)].TrimEnd()
                : baseName;
            string candidate = trimmed + suffix;
            if (!all.Any(p => string.Equals(p.Name, candidate, StringComparison.OrdinalIgnoreCase)))
                return candidate;
        }
    }

    private static void Validate(RoutineProfile p, IReadOnlyList<RoutineProfile> all)
    {
        var errors = new List<string>();
        if (p.Name.Length is < 1 or > MaxNameLength)
            errors.Add($"El nombre debe tener entre 1 y {MaxNameLength} caracteres.");
        else if (all.Any(o => o.Id != p.Id && string.Equals(o.Name, p.Name, StringComparison.OrdinalIgnoreCase)))
            errors.Add("Ya existe un perfil con ese nombre.");

        CheckRange(errors, "Sentado", p.SittingMinutes);
        CheckRange(errors, "De pie", p.StandingMinutes);
        if (p.MovementEnabled) CheckRange(errors, "Movimiento", p.MovementMinutes);

        if (errors.Count > 0) throw new ValidationException(errors);
    }

    private static void CheckRange(List<string> errors, string label, int minutes)
    {
        if (minutes is < MinMinutes or > MaxMinutes)
            errors.Add($"La duración de «{label}» debe estar entre {MinMinutes} y {MaxMinutes} minutos.");
    }

    private async Task RunAsync(Func<Task> action)
    {
        await RunAsync(async () =>
        {
            await action();
            return 0;
        });
    }

    private async Task<T> RunAsync<T>(Func<Task<T>> action)
    {
        T result;
        await gate.Semaphore.WaitAsync();
        try { result = await action(); }
        finally { gate.Semaphore.Release(); }
        Changed?.Invoke(this, EventArgs.Empty);
        return result;
    }
}
