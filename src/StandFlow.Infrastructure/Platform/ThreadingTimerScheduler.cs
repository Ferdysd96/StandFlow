using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using StandFlow.Application.Abstractions;

namespace StandFlow.Infrastructure.Platform;

public sealed class ThreadingTimerScheduler(ILogger<ThreadingTimerScheduler>? logger = null) : ITimerScheduler, IDisposable
{
    private readonly ILogger _log = (ILogger?)logger ?? NullLogger.Instance;
    private readonly object _gate = new();
    private readonly HashSet<Handle> _active = [];
    private bool _disposed;

    public IDisposable Schedule(TimeSpan due, Func<Task> callback)
    {
        var handle = new Handle(this, callback);
        lock (_gate)
        {
            if (_disposed) return handle;
            _active.Add(handle);
        }
        handle.Start(due < TimeSpan.Zero ? TimeSpan.Zero : due);
        return handle;
    }

    public void Dispose()
    {
        Handle[] all;
        lock (_gate)
        {
            _disposed = true;
            all = [.. _active];
            _active.Clear();
        }
        foreach (var h in all) h.Dispose();
    }

    private void Remove(Handle h)
    {
        lock (_gate) _active.Remove(h);
    }

    private sealed class Handle(ThreadingTimerScheduler owner, Func<Task> callback) : IDisposable
    {
        private Timer? _timer;
        private int _cancelled;

        public void Start(TimeSpan due)
        {
            var t = new Timer(OnTick, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _timer = t;
            if (Volatile.Read(ref _cancelled) == 1) { t.Dispose(); return; }
            t.Change(due, Timeout.InfiniteTimeSpan);
        }

        private async void OnTick(object? _)
        {
            if (Volatile.Read(ref _cancelled) == 1) return;
            try
            {
                await callback().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                owner._log.LogError(ex, "Fallo en el callback del timer");
            }
            finally
            {
                Dispose();
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _cancelled, 1) == 1) return;
            _timer?.Dispose();
            owner.Remove(this);
        }
    }
}
