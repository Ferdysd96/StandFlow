using StandFlow.Application.Abstractions;
using StandFlow.Domain.Entities;

namespace StandFlow.Tests.Fakes;

public sealed class FakeNotificationService : INotificationService
{
    public List<NotificationRequest> Shown { get; } = [];
    public List<string> Removed { get; } = [];

    /// <summary>Se invoca en cada Show/Remove (p. ej. para observar el estado del servicio en ese momento).</summary>
    public Action? OnCall { get; set; }

    public event EventHandler<NotificationActivation>? Activated;

    public void Show(NotificationRequest r)
    {
        Shown.Add(r);
        OnCall?.Invoke();
    }

    public void Remove(string tag)
    {
        Removed.Add(tag);
        OnCall?.Invoke();
    }

    public void Activate(NotificationActivation a) => Activated?.Invoke(this, a);
}

public sealed class FakeSoundPlayer : ISoundPlayer
{
    public List<(SoundCue Cue, int Volume)> Played { get; } = [];
    public void Play(SoundCue cue, int volume) => Played.Add((cue, volume));
}

/// <summary>Repositorio de instantáneas cuyo guardado puede fallar a pedido.</summary>
public sealed class FlakySnapshotRepository(ISnapshotRepository inner) : ISnapshotRepository
{
    public bool FailSaves { get; set; }

    public Task<TimerSnapshot?> LoadAsync(CancellationToken ct = default) => inner.LoadAsync(ct);

    public Task SaveAsync(TimerSnapshot snapshot, CancellationToken ct = default) =>
        FailSaves ? throw new IOException("Fallo simulado al guardar la instantánea.") : inner.SaveAsync(snapshot, ct);
}
