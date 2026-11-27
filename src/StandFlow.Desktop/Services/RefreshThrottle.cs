using System.Diagnostics;
using System.Windows.Threading;

namespace StandFlow.Desktop.Services;

/// <summary>
/// Limita un refresco a una vez por intervalo (p. ej. el ruido de checkpoints de <c>SessionService.Changed</c>):
/// si se pide antes de tiempo, se difiere al final del intervalo. Solo hilo de UI.
/// </summary>
public sealed class RefreshThrottle(TimeSpan interval, Action action)
{
    private long _lastRun = -1;
    private DispatcherTimer? _timer;

    public void Request()
    {
        if (_timer is not null) return;
        var due = _lastRun < 0 ? TimeSpan.Zero : interval - Stopwatch.GetElapsedTime(_lastRun);
        if (due <= TimeSpan.Zero)
        {
            Run();
            return;
        }

        _timer = new DispatcherTimer { Interval = due };
        _timer.Tick += (_, _) =>
        {
            Cancel();
            Run();
        };
        _timer.Start();
    }

    /// <summary>Descarta un refresco diferido pendiente.</summary>
    public void Cancel()
    {
        _timer?.Stop();
        _timer = null;
    }

    private void Run()
    {
        _lastRun = Stopwatch.GetTimestamp();
        action();
    }
}
