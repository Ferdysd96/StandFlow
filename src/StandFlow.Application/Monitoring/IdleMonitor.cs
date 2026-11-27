using Microsoft.Extensions.Logging;

using StandFlow.Application.Abstractions;
using StandFlow.Application.Sessions;
using StandFlow.Domain;
using StandFlow.Domain.Entities;
using StandFlow.Domain.Time;
using StandFlow.Domain.Timer;

namespace StandFlow.Application.Monitoring;

/// <summary>
/// Pausa por inactividad (§6): sondea el último input cada <see cref="PollInterval"/>, único polling permitido.
/// Solo sondea con IdleAutoPause activo y la sesión en Running/AwaitingConfirmation (fuera de Movement), o en
/// pausa por inactividad (esta siempre, para poder reanudarla aunque se desactive la opción); si no aplica,
/// cancela el sondeo y lo retoma cuando <see cref="SessionService.Changed"/>
/// (también tras aplicar configuración) lo vuelve aplicable. Sin jornada abierta no hay polling.
/// </summary>
/// <remarks>
/// Al detectar ausencia (<c>ahora − último input ≥ umbral</c>) la pausa se fecha desde el último input. En pausa
/// por inactividad, un input en el último intervalo de sondeo reanuda. Los errores se registran, no se lanzan.
/// </remarks>
public sealed class IdleMonitor : IDisposable
{
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(15);

    private readonly SessionService _session;
    private readonly IIdleDetector _idle;
    private readonly IClock _clock;
    private readonly ITimerScheduler _scheduler;
    private readonly ILogger<IdleMonitor> _logger;

    private readonly Lock _lock = new();
    private IDisposable? _timer;
    // Identifica el sondeo vigente: un callback de un timer ya reemplazado o cancelado no hace nada.
    private long _generation;
    private bool _started;
    private bool _disposed;

    public IdleMonitor(SessionService session, IIdleDetector idle, IClock clock, ITimerScheduler scheduler,
        ILogger<IdleMonitor> logger)
    {
        _session = session;
        _idle = idle;
        _clock = clock;
        _scheduler = scheduler;
        _logger = logger;
    }

    public void Start()
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_started) return;
            _started = true;
        }

        _session.Changed += OnSessionChanged;
        UpdatePolling();
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            CancelLocked();
        }

        _session.Changed -= OnSessionChanged;
    }

    private void OnSessionChanged(object? sender, EventArgs e) => UpdatePolling();

    /// <summary>Programa el sondeo si aplica y no hay uno pendiente; lo cancela si no aplica.</summary>
    private void UpdatePolling()
    {
        try
        {
            var applies = Applies(_session.Current.Engine, _session.Settings);
            lock (_lock)
            {
                if (_disposed) return;
                if (!applies)
                {
                    CancelLocked();
                    return;
                }

                if (_timer is null)
                {
                    var generation = ++_generation;
                    _timer = _scheduler.Schedule(PollInterval, () => PollAsync(generation));
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo programar el sondeo de inactividad.");
        }
    }

    private async Task PollAsync(long generation)
    {
        lock (_lock)
        {
            if (_disposed || generation != _generation) return;
            _timer = null;
        }

        try
        {
            var view = _session.Current.Engine;
            var settings = _session.Settings;
            if (!Applies(view, settings)) return;

            var lastInput = _idle.GetLastInputUtc();
            var idleFor = _clock.UtcNow - lastInput;
            if (view.State is TimerState.Running or TimerState.AwaitingConfirmation)
            {
                if (idleFor >= TimeSpan.FromMinutes(settings.IdleThresholdMinutes))
                {
                    _logger.LogInformation("Inactividad desde {LastInput}: pausa automática.", lastInput);
                    await _session.AutoPauseAsync(PauseReason.Idle, lastInput).ConfigureAwait(false);
                }
            }
            else if (idleFor < PollInterval)
            {
                await _session.AutoResumeAsync(PauseReason.Idle).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error en el sondeo de inactividad.");
        }
        finally
        {
            UpdatePolling();
        }
    }

    private void CancelLocked()
    {
        _generation++;
        _timer?.Dispose();
        _timer = null;
    }

    private static bool Applies(EngineView view, UserSettings settings) => view switch
    {
        // Durante Movement no se pausa por inactividad (el usuario está lejos del teclado a propósito).
        { State: TimerState.Running or TimerState.AwaitingConfirmation } =>
            settings.IdleAutoPause && view.Current != ActivityType.Movement,
        // Una pausa por inactividad siempre se vigila para reanudarla, aunque se haya desactivado la opción.
        { State: TimerState.Paused, PauseReason: PauseReason.Idle } => true,
        _ => false,
    };
}
