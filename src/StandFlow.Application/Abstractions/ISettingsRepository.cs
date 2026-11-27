using StandFlow.Domain.Entities;

namespace StandFlow.Application.Abstractions;

public interface ISettingsRepository
{
    Task<UserSettings> GetAsync(CancellationToken ct = default);
    Task SaveAsync(UserSettings settings, CancellationToken ct = default);
}
