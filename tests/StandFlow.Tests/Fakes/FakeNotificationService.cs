using StandFlow.Application.Abstractions;

namespace StandFlow.Tests.Fakes;

public sealed class FakeNotificationService : INotificationService
{
    public List<NotificationRequest> Shown { get; } = [];
    public List<string> Removed { get; } = [];

    public event EventHandler<NotificationActivation>? Activated;

    public void Show(NotificationRequest r) => Shown.Add(r);
    public void Remove(string tag) => Removed.Add(tag);

    public void Activate(NotificationActivation a) => Activated?.Invoke(this, a);
}

public sealed class FakeSoundPlayer : ISoundPlayer
{
    public List<(SoundCue Cue, int Volume)> Played { get; } = [];
    public void Play(SoundCue cue, int volume) => Played.Add((cue, volume));
}
