using StandFlow.Application.Abstractions;

namespace StandFlow.Tests.Fakes;

/// <summary>Programador manual: las ejecuciones vencen según el <see cref="FakeClock"/> y corren con <see cref="RunDueAsync"/>.</summary>
public sealed class FakeScheduler(FakeClock clock) : ITimerScheduler
{
    private readonly List<Entry> _entries = [];

    public TimeSpan? LastDue { get; private set; }

    /// <summary>Próximo vencimiento pendiente (no desechado ni ejecutado).</summary>
    public DateTimeOffset? NextDueUtc => _entries.Where(e => !e.Disposed).OrderBy(e => e.DueUtc).FirstOrDefault()?.DueUtc;

    public IDisposable Schedule(TimeSpan due, Func<Task> callback)
    {
        LastDue = due;
        var entry = new Entry(clock.UtcNow + due, callback);
        _entries.Add(entry);
        return entry;
    }

    /// <summary>Ejecuta, en orden, todo lo vencido a <paramref name="now"/> (incluido lo que se reprograme vencido).</summary>
    public async Task RunDueAsync(DateTimeOffset now)
    {
        for (var guard = 0; guard < 10_000; guard++)
        {
            var next = _entries.Where(e => !e.Disposed && e.DueUtc <= now).OrderBy(e => e.DueUtc).FirstOrDefault();
            if (next is null) return;
            next.Dispose();
            await next.Callback();
        }

        throw new InvalidOperationException("El programador no converge: reprogramación vencida en bucle.");
    }

    /// <summary>Avanza el reloj de vencimiento en vencimiento hasta cubrir <paramref name="span"/>.</summary>
    public async Task RunForAsync(TimeSpan span)
    {
        var end = clock.UtcNow + span;
        while (NextDueUtc is { } due && due <= end)
        {
            if (due > clock.UtcNow) clock.Advance(due - clock.UtcNow);
            await RunDueAsync(clock.UtcNow);
        }

        if (end > clock.UtcNow) clock.Advance(end - clock.UtcNow);
    }

    private sealed class Entry(DateTimeOffset dueUtc, Func<Task> callback) : IDisposable
    {
        public DateTimeOffset DueUtc { get; } = dueUtc;
        public Func<Task> Callback { get; } = callback;
        public bool Disposed { get; private set; }
        public void Dispose() => Disposed = true;
    }
}
