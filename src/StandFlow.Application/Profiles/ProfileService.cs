using StandFlow.Application.Abstractions;
using StandFlow.Application.Resources;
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

    public event EventHandler? Changed;

    public Task<IReadOnlyList<RoutineProfile>> GetAllAsync() => profiles.GetAllAsync();

    public async Task<RoutineProfile> GetActiveAsync()
    {
        var s = await settings.GetAsync();
        return await profiles.GetAsync(s.ActiveProfileId)
            ?? throw new ValidationException(Messages.ProfileActiveMissing);
    }

    public async Task SetActiveAsync(Guid id)
    {
        UserSettings? applied = null;
        await RunAsync(async () =>
        {
            var profile = await profiles.GetAsync(id) ?? throw new ValidationException(Messages.ProfileNotFound);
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
        var source = all.FirstOrDefault(p => p.Id == id) ?? throw new ValidationException(Messages.ProfileNotFound);
        var copy = new RoutineProfile
        {
            Id = Guid.NewGuid(),
            Name = NextCopyName(ProfileNames.Display(source), all),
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
        var existing = all.FirstOrDefault(x => x.Id == p.Id) ?? throw new ValidationException(Messages.ProfileNotFound);
        if (existing.IsBuiltIn) throw new ValidationException(Messages.ProfileBuiltInReadOnly);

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
        var existing = await profiles.GetAsync(id) ?? throw new ValidationException(Messages.ProfileNotFound);
        if (existing.IsBuiltIn) throw new ValidationException(Messages.ProfileBuiltInReadOnly);
        var s = await settings.GetAsync();
        if (s.ActiveProfileId == id) throw new ValidationException(Messages.ProfileCannotDeleteActive);
        await profiles.DeleteAsync(id);
    });

    private static int ToMinutes(TimeSpan t) => (int)Math.Round(t.TotalMinutes);

    private static string NextCopyName(string baseName, IReadOnlyList<RoutineProfile> all)
    {
        for (int n = 1; ; n++)
        {
            string suffix = n == 1
                ? Messages.ProfileCopySuffix
                : Messages.Format(Messages.ProfileCopySuffixNumberedFormat, n);
            string trimmed = baseName.Length + suffix.Length > MaxNameLength
                ? baseName[..(MaxNameLength - suffix.Length)].TrimEnd()
                : baseName;
            string candidate = trimmed + suffix;
            if (!all.Any(p => NameMatches(p, candidate)))
                return candidate;
        }
    }

    /// <summary>El nombre coincide con el guardado o con el que se muestra (perfiles sembrados traducidos).</summary>
    private static bool NameMatches(RoutineProfile p, string name) =>
        string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)
        || string.Equals(ProfileNames.Display(p), name, StringComparison.OrdinalIgnoreCase);

    private static void Validate(RoutineProfile p, IReadOnlyList<RoutineProfile> all)
    {
        var errors = new List<string>();
        if (p.Name.Length is < 1 or > MaxNameLength)
            errors.Add(Messages.Format(Messages.ProfileNameLengthFormat, MaxNameLength));
        else if (all.Any(o => o.Id != p.Id && NameMatches(o, p.Name)))
            errors.Add(Messages.ProfileNameDuplicate);

        CheckRange(errors, Messages.ActivitySitting, p.SittingMinutes);
        CheckRange(errors, Messages.ActivityStanding, p.StandingMinutes);
        if (p.MovementEnabled) CheckRange(errors, Messages.ActivityMovement, p.MovementMinutes);

        if (errors.Count > 0) throw new ValidationException(errors);
    }

    private static void CheckRange(List<string> errors, string label, int minutes)
    {
        if (minutes is < MinMinutes or > MaxMinutes)
            errors.Add(Messages.Format(Messages.ProfileDurationRangeFormat, label, MinMinutes, MaxMinutes));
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
