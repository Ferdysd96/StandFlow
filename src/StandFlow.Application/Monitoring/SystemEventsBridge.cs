using Microsoft.Extensions.Logging;

using StandFlow.Application.Abstractions;
using StandFlow.Application.Sessions;
using StandFlow.Domain;

namespace StandFlow.Application.Monitoring;

/// <summary>
/// Traduce los eventos del sistema a comandos de la sesión: bloqueo → pausa Lock, desbloqueo → reanuda Lock,
/// suspensión → pausa Suspend, reanudación → reanuda Suspend, cambio de hora → refresca la zona del reloj y
/// re-ancla la sesión. Las reglas (PauseOnLock, Movement, cambio de fecha) las aplica el motor.
/// </summary>
/// <remarks>
/// Los eventos llegan en el hilo de <see cref="ISystemEventsSource"/>; los comandos se encadenan en el pool de
/// hilos en el orden de llegada (un bloqueo y desbloqueo seguidos nunca se invierten). Ante una suspensión el
/// manejador espera, acotado a <see cref="SuspendWait"/>, a que la pausa quede persistida antes de que el equipo
/// duerma. Los errores se registran, no se lanzan.
/// </remarks>
public sealed class SystemEventsBridge : IDisposable
{
    public static readonly TimeSpan SuspendWait = TimeSpan.FromSeconds(2);

    private readonly ISystemEventsSource _events;
    private readonly SessionService _session;
    private readonly ITimeZoneRefresher _timeZone;
    private readonly ILogger<SystemEventsBridge> _logger;

    private readonly Lock _lock = new();
    private Task _tail = Task.CompletedTask;
    private bool _started;
    private bool _disposed;

    public SystemEventsBridge(ISystemEventsSource events, SessionService session, ITimeZoneRefresher timeZone,
        ILogger<SystemEventsBridge> logger)
    {
        _events = events;
        _session = session;
        _timeZone = timeZone;
        _logger = logger;
    }

    /// <summary>Para pruebas: se completa cuando terminan los comandos encolados hasta ahora (nunca falla).</summary>
    internal Task Completion
    {
        get { lock (_lock) return _tail; }
    }

    public void Start()
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_started) return;
            _started = true;
        }

        _events.SessionLocked += OnLocked;
        _events.SessionUnlocked += OnUnlocked;
        _events.Suspending += OnSuspending;
        _events.Resumed += OnResumed;
        _events.TimeChanged += OnTimeChanged;
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
        }

        _events.SessionLocked -= OnLocked;
        _events.SessionUnlocked -= OnUnlocked;
        _events.Suspending -= OnSuspending;
        _events.Resumed -= OnResumed;
        _events.TimeChanged -= OnTimeChanged;
    }

    private void OnLocked(object? sender, EventArgs e) =>
        Enqueue("bloqueo de sesión", () => _session.AutoPauseAsync(PauseReason.Lock));

    private void OnUnlocked(object? sender, EventArgs e) =>
        Enqueue("desbloqueo de sesión", () => _session.AutoResumeAsync(PauseReason.Lock));

    private void OnSuspending(object? sender, EventArgs e)
    {
        var pending = Enqueue("suspensión", () => _session.AutoPauseAsync(PauseReason.Suspend));
        try
        {
            if (!pending.Wait(SuspendWait))
                _logger.LogWarning("La pausa por suspensión no terminó de persistirse antes de {Wait}.", SuspendWait);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al esperar la pausa por suspensión.");
        }
    }

    private void OnResumed(object? sender, EventArgs e) =>
        Enqueue("reanudación", () => _session.AutoResumeAsync(PauseReason.Suspend));

    private void OnTimeChanged(object? sender, EventArgs e) => Enqueue("cambio de hora", () =>
    {
        // Primero la zona: la sesión re-ancla y recalcula la fecha local con la zona nueva.
        try
        {
            _timeZone.Refresh();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo refrescar la zona horaria local.");
        }

        return _session.ClockChangedAsync();
    });

    /// <summary>Encadena el comando tras los anteriores; devuelve la cola resultante (nunca falla).</summary>
    private Task Enqueue(string name, Func<Task> command)
    {
        lock (_lock)
        {
            if (_disposed) return _tail;
            _tail = _tail
                .ContinueWith(_ => RunAsync(name, command), CancellationToken.None,
                    TaskContinuationOptions.None, TaskScheduler.Default)
                .Unwrap();
            return _tail;
        }
    }

    private async Task RunAsync(string name, Func<Task> command)
    {
        try
        {
            await command().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al atender el evento de sistema: {Event}.", name);
        }
    }
}
