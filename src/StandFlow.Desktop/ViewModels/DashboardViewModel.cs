using System.Globalization;
using System.Windows.Media;
using System.Windows.Threading;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using Microsoft.Extensions.Logging;
using SkiaSharp;

using StandFlow.Application.Sessions;
using StandFlow.Desktop.Resources;
using StandFlow.Desktop.Services;
using StandFlow.Domain;
using StandFlow.Domain.Statistics;
using StandFlow.Domain.Time;
using StandFlow.Domain.Timer;

namespace StandFlow.Desktop.ViewModels;

/// <summary>
/// Dashboard (§7). <see cref="SessionService.Current"/> solo se reconstruye en comandos y checkpoints (≤ 60 s), así que
/// el reloj se extrapola: mientras corre (Running o AwaitingConfirmation) el activo mostrado es el de la vista más el
/// tiempo monotónico transcurrido desde que se observó. El reloj se refresca cada 1 s solo con la página visible;
/// totales, dona y línea temporal se recalculan en cada <see cref="SessionService.Changed"/> y cada 30 s.
/// </summary>
public sealed partial class DashboardViewModel : SectionViewModel
{
    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(1);
    private const int TotalsEveryTicks = 30;

    private readonly SessionService _session;
    private readonly DialogService _dialogs;
    private readonly UiDispatcher _ui;
    private readonly IClock _clock;
    private readonly ILogger<DashboardViewModel> _logger;

    private readonly ObservableValue _sittingMinutes = new(0d);
    private readonly ObservableValue _standingMinutes = new(0d);
    private readonly ObservableValue _movementMinutes = new(0d);

    // Última vista de la sesión y la marca monotónica en que se observó. Se escribe desde el hilo de Changed.
    private Observation? _observation;

    private DispatcherTimer? _timer;
    private object? _owner;
    private bool _visible;
    private bool _recoveryDismissed;
    private int _ticks;
    private TimerState? _lastState;
    private ActivityType? _lastActivity;
    private bool _lastMovementEnabled = true;

    private sealed record Observation(SessionSnapshotView View, long At);

    public DashboardViewModel(SessionService session, DialogService dialogs, UiDispatcher ui, IClock clock,
        ILogger<DashboardViewModel> logger) : base(Strings.NavDashboard, Strings.DashboardDescription)
    {
        _session = session;
        _dialogs = dialogs;
        _ui = ui;
        _clock = clock;
        _logger = logger;

        InitialActivities =
        [
            new(ActivityType.Sitting, Strings.ActivitySitting),
            new(ActivityType.Standing, Strings.ActivityStanding),
            new(ActivityType.Movement, Strings.ActivityMovement),
        ];
        _selectedInitialActivity = InitialActivities[0];

        DistributionSeries =
        [
            Pie(Strings.ActivitySitting, "SittingColor", _sittingMinutes),
            Pie(Strings.ActivityStanding, "StandingColor", _standingMinutes),
            Pie(Strings.ActivityMovement, "MovementColor", _movementMinutes),
        ];

        // Singleton con la misma vida que la sesión: la suscripción es permanente y solo registra la marca de
        // observación (barato); el trabajo de UI se hace solo con la página adjunta.
        _session.Changed += OnSessionChanged;
        Interlocked.CompareExchange(ref _observation, ObserveInitial(_session.Current), null);
        Refresh();
    }

    public IReadOnlyList<Option<ActivityType>> InitialActivities { get; }

    public string SwitchToSittingName { get; } = Strings.Format(Strings.DashboardSwitchToFormat, Strings.ActivitySitting);

    public string SwitchToStandingName { get; } = Strings.Format(Strings.DashboardSwitchToFormat, Strings.ActivityStanding);

    public string SwitchToMovementName { get; } = Strings.Format(Strings.DashboardSwitchToFormat, Strings.ActivityMovement);

    /// <summary>Dona de distribución del día (minutos). Las series se crean una vez; solo cambian sus valores.</summary>
    public ISeries[] DistributionSeries { get; }

    [ObservableProperty] private Option<ActivityType> _selectedInitialActivity;

    // Estado.
    [ObservableProperty] private bool _isIdle = true;
    [ObservableProperty] private bool _isRunning;
    [ObservableProperty] private bool _isPaused;
    [ObservableProperty] private bool _isAwaiting;
    [ObservableProperty] private bool _hasDay;
    [ObservableProperty] private string _stateText = "";
    [ObservableProperty] private string _currentActivityText = "";
    [ObservableProperty] private string _nextActivityText = "";
    [ObservableProperty] private string _remainingText = "";
    [ObservableProperty] private string _timerCaption = "";
    [ObservableProperty] private string _timerAutomationName = "";
    [ObservableProperty] private double _progress;
    [ObservableProperty] private Brush _activityBrush = Brushes.Gray;
    [ObservableProperty] private string _awaitingTitle = "";
    [ObservableProperty] private string _snoozeText = "";
    [ObservableProperty] private bool _movementEnabled = true;
    [ObservableProperty] private string? _movementTooltip;

    // Hoy.
    [ObservableProperty] private string _todaySittingText = "0:00";
    [ObservableProperty] private string _todayStandingText = "0:00";
    [ObservableProperty] private string _todayMovementText = "0:00";
    [ObservableProperty] private bool _hasGoal;
    [ObservableProperty] private string _goalText = "";
    [ObservableProperty] private double _goalProgress;
    [ObservableProperty] private bool _hasActivityToday;
    [ObservableProperty] private IReadOnlyList<TimelineBlock> _timelineBlocks = [];
    [ObservableProperty] private DateTime _timelineStart;
    [ObservableProperty] private DateTime _timelineEnd;
    [ObservableProperty] private string _timelineStartText = "";
    [ObservableProperty] private string _timelineEndText = "";

    // Banners.
    [ObservableProperty] private bool _endPromptVisible;
    [ObservableProperty] private bool _hasRecovery;
    [ObservableProperty] private string _recoveryMessage = "";
    [ObservableProperty] private bool _hasError;
    [ObservableProperty] private string _errorMessage = "";

    /// <summary>Se llama desde <c>Loaded</c> de la página; <paramref name="owner"/> es la página.</summary>
    public void Attach(object owner, bool visible)
    {
        _owner = owner;
        _visible = visible;
        Refresh();
        SyncTimer();
    }

    /// <summary>Se llama desde <c>Unloaded</c>; ignora páginas que ya no son la adjunta.</summary>
    public void Detach(object owner)
    {
        if (!ReferenceEquals(_owner, owner)) return;
        _owner = null;
        _visible = false;
        SyncTimer();
    }

    /// <summary>Visibilidad de la página (y de la ventana): el reloj de 1 s solo corre si es visible.</summary>
    public void SetVisible(object owner, bool visible)
    {
        if (!ReferenceEquals(_owner, owner) || _visible == visible) return;
        _visible = visible;
        if (visible) Refresh();
        SyncTimer();
    }

    private void SyncTimer()
    {
        if (_owner is not null && _visible)
        {
            if (_timer is null)
            {
                _timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TickInterval };
                _timer.Tick += OnTick;
            }

            if (!_timer.IsEnabled)
            {
                _ticks = 0;
                _timer.Start();
            }
        }
        else
        {
            _timer?.Stop();
        }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        UpdateClock();
        if (++_ticks % TotalsEveryTicks == 0) UpdateToday();
    }

    private void OnSessionChanged(object? sender, EventArgs e)
    {
        Volatile.Write(ref _observation, new Observation(_session.Current, _clock.MonotonicTimestamp));
        _ui.Post(() =>
        {
            if (_owner is not null) Refresh();
        });
    }

    /// <summary>
    /// Primera vista: puede haberse publicado antes de crear el ViewModel. El segmento en curso de la vista termina
    /// en el instante de su publicación, así que la marca de observación se retrocede hasta ese instante.
    /// </summary>
    private Observation ObserveInitial(SessionSnapshotView view)
    {
        var at = _clock.MonotonicTimestamp;
        if (Live(view) is { } live)
        {
            var behind = _clock.UtcNow - live.EndUtc;
            if (behind > TimeSpan.Zero) at -= behind.Ticks;
        }

        return new Observation(view, at);
    }

    private Observation Current => Volatile.Read(ref _observation)!;

    private void Refresh()
    {
        UpdateClock();
        UpdateToday();
        UpdateBanners();
    }

    /// <summary>Tiempo monotónico desde que se observó la vista (≥ 0).</summary>
    private TimeSpan SinceObserved(Observation o)
    {
        var t = _clock.Between(o.At, _clock.MonotonicTimestamp);
        return t > TimeSpan.Zero ? t : TimeSpan.Zero;
    }

    private static bool Counting(TimerState s) => s is TimerState.Running or TimerState.AwaitingConfirmation;

    private void UpdateClock()
    {
        var o = Current;
        var e = o.View.Engine;
        var durations = _session.Durations;
        var delta = Counting(e.State) ? SinceObserved(o) : TimeSpan.Zero;
        var active = e.Active + delta;
        var remaining = e.Planned > active ? e.Planned - active : TimeSpan.Zero;
        var overtime = active > e.Planned ? active - e.Planned : TimeSpan.Zero;

        IsIdle = e.State == TimerState.Idle;
        IsRunning = e.State == TimerState.Running;
        IsPaused = e.State == TimerState.Paused;
        IsAwaiting = e.State == TimerState.AwaitingConfirmation;
        HasDay = !IsIdle;

        StateText = e.State switch
        {
            TimerState.Running => Strings.StateRunning,
            TimerState.AwaitingConfirmation => Strings.StateAwaiting,
            TimerState.Paused => Strings.Format(Strings.StatePausedFormat, PauseReasonText(e.PauseReason)),
            _ => "",
        };
        CurrentActivityText = e.Current is { } current ? ActivityName(current) : "";
        NextActivityText = e.Next is { } next
            ? Strings.Format(Strings.DashboardNextFormat, ActivityName(next), WholeMinutes(durations.For(next)))
            : "";
        AwaitingTitle = e.State == TimerState.AwaitingConfirmation && e.Next is { } n
            ? NotificationComposer.TransitionTitle(n, durations)
            : "";

        RemainingText = overtime > TimeSpan.Zero ? "+" + Clock(overtime, ceiling: false) : Clock(remaining, ceiling: true);
        TimerCaption = e.State switch
        {
            TimerState.Paused => Strings.CaptionPaused,
            _ when overtime > TimeSpan.Zero => Strings.CaptionOvertime,
            _ => Strings.CaptionRemaining,
        };
        TimerAutomationName = IsIdle ? "" : Strings.Format(Strings.DashboardTimerFormat, CurrentActivityText, RemainingText, TimerCaption);
        Progress = e.Planned > TimeSpan.Zero ? Math.Clamp(active / e.Planned, 0, 1) : 0;
        ActivityBrush = BrushFor(e.State == TimerState.Paused ? null : e.Current);

        var movementEnabled = durations.MovementEnabled;
        MovementEnabled = movementEnabled;
        MovementTooltip = movementEnabled ? null : Strings.DashboardMovementDisabled;

        if (_lastState != e.State || _lastActivity != e.Current || _lastMovementEnabled != movementEnabled)
        {
            _lastState = e.State;
            _lastActivity = e.Current;
            _lastMovementEnabled = movementEnabled;
            NotifyCommands();
        }
    }

    private void UpdateToday()
    {
        var o = Current;
        var v = o.View;
        var e = v.Engine;
        var elapsed = e.State == TimerState.Idle ? TimeSpan.Zero : SinceObserved(o);
        var delta = Counting(e.State) ? elapsed : TimeSpan.Zero;

        var sitting = v.TodaySitting + (e.Current == ActivityType.Sitting ? delta : TimeSpan.Zero);
        var standing = v.TodayStanding + (e.Current == ActivityType.Standing ? delta : TimeSpan.Zero);
        var movement = v.TodayMovement + (e.Current == ActivityType.Movement ? delta : TimeSpan.Zero);

        TodaySittingText = HoursMinutes(sitting);
        TodayStandingText = HoursMinutes(standing);
        TodayMovementText = HoursMinutes(movement);

        HasGoal = v.StandingGoal > TimeSpan.Zero;
        GoalText = HasGoal
            ? Strings.Format(Strings.GoalFormat, (int)standing.TotalMinutes, WholeMinutes(v.StandingGoal))
            : Strings.GoalNone;
        GoalProgress = HasGoal ? Math.Clamp(standing / v.StandingGoal, 0, 1) : 0;

        // Valores redondeados al minuto: la dona solo se anima cuando cambia algo visible.
        SetIfChanged(_sittingMinutes, Math.Floor(sitting.TotalMinutes));
        SetIfChanged(_standingMinutes, Math.Floor(standing.TotalMinutes));
        SetIfChanged(_movementMinutes, Math.Floor(movement.TotalMinutes));
        HasActivityToday = sitting + standing + movement >= TimeSpan.FromMinutes(1);

        UpdateTimeline(v, elapsed);
    }

    private void UpdateTimeline(SessionSnapshotView v, TimeSpan elapsed)
    {
        var now = _clock.UtcNow;
        var zone = _clock.LocalZone;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        var settings = _session.Settings;

        var segments = v.TodaySegments;
        if (elapsed > TimeSpan.Zero && v.Engine.SegmentId is { } liveId)
        {
            segments = segments
                .Select(s => s.Id == liveId ? Extend(s, elapsed, v.Engine.State == TimerState.Paused) : s)
                .ToList();
        }

        var midnight = LocalToUtc(today, TimeOnly.MinValue, zone);
        var start = LocalToUtc(today, settings.WorkStart, zone);
        var end = LocalToUtc(today, settings.WorkEnd, zone);
        if (end < start) end = start;
        if (segments.Count > 0)
        {
            var first = segments.Min(s => s.StartUtc);
            if (first < start) start = first < midnight ? midnight : first;
        }

        if (now > end) end = now;

        TimelineBlocks = TimelineBuilder.Build(segments, start, end);
        TimelineStart = TimeZoneInfo.ConvertTime(start, zone).DateTime;
        TimelineEnd = TimeZoneInfo.ConvertTime(end, zone).DateTime;
        TimelineStartText = TimelineStart.ToString("HH:mm", CultureInfo.InvariantCulture);
        TimelineEndText = TimelineEnd.ToString("HH:mm", CultureInfo.InvariantCulture);
    }

    /// <summary>Alarga el segmento en curso hasta ahora; en pausa también su pausa abierta (la que termina con él).</summary>
    private static SegmentRecord Extend(SegmentRecord s, TimeSpan elapsed, bool paused)
    {
        var end = s.EndUtc + elapsed;
        // El fin de la pausa abierta y el del segmento se derivan por caminos distintos: se tolera un segundo.
        var openFrom = s.EndUtc - TimeSpan.FromSeconds(1);
        var pauses = paused
            ? s.Pauses.Select(p => p.EndUtc >= openFrom ? p with { EndUtc = end } : p).ToList()
            : s.Pauses;
        return s with { EndUtc = end, Pauses = pauses };
    }

    private void UpdateBanners()
    {
        var v = Current.View;
        EndPromptVisible = v.EndPromptActive;
        SnoozeText = Strings.Format(Strings.ActionSnoozeFormat, _session.Settings.SnoozeMinutes);

        var message = _recoveryDismissed ? null : RecoveryText(v.LastRecovery, _session.LastRecoveryAtUtc);
        HasRecovery = message is not null;
        RecoveryMessage = message ?? "";
    }

    private string? RecoveryText(RecoveryOutcome? outcome, DateTimeOffset? atUtc)
    {
        if (atUtc is not { } at) return null;
        var format = outcome switch
        {
            RecoveryOutcome.ClosedAfterCrash => Strings.RecoveryCrashFormat,
            RecoveryOutcome.ClosedDayAfterExit => Strings.RecoveryExitFormat,
            _ => null,
        };
        if (format is null) return null;

        var zone = _clock.LocalZone;
        var local = TimeZoneInfo.ConvertTime(at, zone).DateTime;
        var today = TimeZoneInfo.ConvertTime(_clock.UtcNow, zone).Date;
        var when = local.Date == today
            ? local.ToString("HH:mm", CultureInfo.InvariantCulture)
            : local.ToString("dd-MM-yyyy HH:mm", CultureInfo.InvariantCulture);
        return Strings.Format(format, when);
    }

    // ---- Comandos ----

    private bool CanStartDay() => IsIdle;

    private bool CanPause() => IsRunning || IsAwaiting;

    private bool CanResume() => IsPaused;

    private bool CanTogglePause() => HasDay;

    private bool CanSkip() => HasDay;

    private bool CanAwaitingAction() => IsAwaiting;

    private bool CanExtend() => IsRunning || IsAwaiting;

    private bool CanReset() => IsRunning || IsPaused;

    private bool CanEndDay() => HasDay;

    private bool CanSwitchTo(ActivityType t) =>
        HasDay && Current.View.Engine.Current != t && (t != ActivityType.Movement || MovementEnabled);

    private void NotifyCommands()
    {
        StartDayCommand.NotifyCanExecuteChanged();
        PauseCommand.NotifyCanExecuteChanged();
        ResumeCommand.NotifyCanExecuteChanged();
        TogglePauseCommand.NotifyCanExecuteChanged();
        SkipCommand.NotifyCanExecuteChanged();
        ConfirmCommand.NotifyCanExecuteChanged();
        SnoozeCommand.NotifyCanExecuteChanged();
        ExtendCommand.NotifyCanExecuteChanged();
        SwitchToCommand.NotifyCanExecuteChanged();
        ResetCommand.NotifyCanExecuteChanged();
        EndDayCommand.NotifyCanExecuteChanged();
        EndDayNowCommand.NotifyCanExecuteChanged();
        KeepWorkingCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanStartDay))]
    private Task StartDayAsync()
    {
        var initial = SelectedInitialActivity.Value;
        return RunAsync(() => _session.StartDayAsync(initial), "comenzar jornada");
    }

    [RelayCommand(CanExecute = nameof(CanPause))]
    private Task PauseAsync() => RunAsync(_session.PauseAsync, "pausar");

    [RelayCommand(CanExecute = nameof(CanResume))]
    private Task ResumeAsync() => RunAsync(_session.ResumeAsync, "reanudar");

    /// <summary>Atajo Espacio: pausa o reanuda según el estado.</summary>
    [RelayCommand(CanExecute = nameof(CanTogglePause))]
    private Task TogglePauseAsync() =>
        IsPaused ? RunAsync(_session.ResumeAsync, "reanudar") : RunAsync(_session.PauseAsync, "pausar");

    [RelayCommand(CanExecute = nameof(CanSkip))]
    private Task SkipAsync() => RunAsync(_session.SkipAsync, "saltar");

    [RelayCommand(CanExecute = nameof(CanAwaitingAction))]
    private Task ConfirmAsync() => RunAsync(_session.ConfirmAsync, "confirmar cambio");

    [RelayCommand(CanExecute = nameof(CanAwaitingAction))]
    private Task SnoozeAsync() => RunAsync(_session.SnoozeAsync, "posponer");

    [RelayCommand(CanExecute = nameof(CanExtend))]
    private Task ExtendAsync(int minutes) => RunAsync(() => _session.ExtendAsync(minutes), "extender");

    [RelayCommand(CanExecute = nameof(CanSwitchTo))]
    private Task SwitchToAsync(ActivityType type) => RunAsync(() => _session.SwitchToAsync(type), "cambiar de actividad");

    [RelayCommand(CanExecute = nameof(CanReset))]
    private Task ResetAsync() => RunAsync(_session.ResetAsync, "reiniciar segmento");

    [RelayCommand(CanExecute = nameof(CanEndDay))]
    private async Task EndDayAsync()
    {
        bool confirmed;
        try
        {
            confirmed = await _dialogs.ConfirmAsync(
                Strings.EndDayTitle, Strings.EndDayMessage, Strings.ActionEndDay, Strings.ActionCancel);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo mostrar la confirmación de fin de jornada.");
            ShowError();
            return;
        }

        if (confirmed) await RunAsync(_session.EndDayAsync, "finalizar jornada");
    }

    /// <summary>"Finalizar" del banner de fin de horario: el banner ya es la pregunta, no se vuelve a confirmar.</summary>
    [RelayCommand(CanExecute = nameof(CanEndDay))]
    private Task EndDayNowAsync() => RunAsync(_session.EndDayAsync, "finalizar jornada");

    [RelayCommand(CanExecute = nameof(CanEndDay))]
    private Task KeepWorkingAsync() => RunAsync(_session.KeepWorkingAsync, "seguir trabajando");

    // El InfoBar de recuperación se cierra con su propio botón (IsOpen TwoWay): equivale a DismissRecovery.
    partial void OnHasRecoveryChanged(bool value)
    {
        if (!value) _recoveryDismissed = true;
    }

    [RelayCommand]
    private void DismissRecovery()
    {
        _recoveryDismissed = true;
        HasRecovery = false;
        RecoveryMessage = "";
    }

    private async Task RunAsync(Func<Task> command, string name)
    {
        HasError = false;
        try
        {
            await Background.RunAsync(command);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al ejecutar '{Command}' desde el dashboard.", name);
            ShowError();
        }
    }

    private void ShowError()
    {
        ErrorMessage = Strings.ErrorCommandFailed;
        HasError = true;
    }

    // ---- Utilidades ----

    private static SegmentRecord? Live(SessionSnapshotView view) =>
        view.Engine.SegmentId is { } id ? view.TodaySegments.FirstOrDefault(s => s.Id == id) : null;

    private static void SetIfChanged(ObservableValue target, double value)
    {
        if (target.Value != value) target.Value = value;
    }

    private static PieSeries<ObservableValue> Pie(string name, string colorKey, ObservableValue value)
    {
        var c = System.Windows.Application.Current.TryFindResource(colorKey) is Color color ? color : Colors.Gray;
        return new PieSeries<ObservableValue>
        {
            Name = name,
            Values = [value],
            Fill = new SolidColorPaint(new SKColor(c.R, c.G, c.B, c.A)),
            InnerRadius = 40,
            HoverPushout = 4,
            ToolTipLabelFormatter = p => HoursMinutes(TimeSpan.FromMinutes(p.Model?.Value ?? 0)),
        };
    }

    private static Brush BrushFor(ActivityType? t) =>
        System.Windows.Application.Current.TryFindResource(t switch
        {
            ActivityType.Sitting => "SittingBrush",
            ActivityType.Standing => "StandingBrush",
            ActivityType.Movement => "MovementBrush",
            _ => "PausedBrush",
        }) as Brush ?? Brushes.Gray;

    private static string ActivityName(ActivityType t) => NotificationComposer.ActivityName(t);

    private static string PauseReasonText(PauseReason? r) => r switch
    {
        PauseReason.Idle => Strings.PauseReasonIdle,
        PauseReason.Lock => Strings.PauseReasonLock,
        PauseReason.Suspend => Strings.PauseReasonSuspend,
        PauseReason.AppClosed => Strings.PauseReasonAppClosed,
        PauseReason.Recovery => Strings.PauseReasonRecovery,
        _ => Strings.PauseReasonManual,
    };

    private static int WholeMinutes(TimeSpan t) => (int)Math.Round(t.TotalMinutes, MidpointRounding.AwayFromZero);

    /// <summary>"mm:ss" (los minutos pueden pasar de 59). Con <paramref name="ceiling"/> el segundo en curso cuenta entero.</summary>
    private static string Clock(TimeSpan t, bool ceiling)
    {
        var seconds = ceiling ? (long)Math.Ceiling(t.TotalSeconds - 1e-6) : (long)Math.Floor(t.TotalSeconds);
        if (seconds < 0) seconds = 0;
        return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}", seconds / 60, seconds % 60);
    }

    /// <summary>"h:mm".</summary>
    private static string HoursMinutes(TimeSpan t)
    {
        var minutes = (long)Math.Floor(Math.Max(0, t.TotalMinutes));
        return Strings.Format(Strings.DurationShortFormat, minutes / 60, minutes % 60);
    }

    private static DateTimeOffset LocalToUtc(DateOnly date, TimeOnly time, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(time, DateTimeKind.Unspecified);
        while (zone.IsInvalidTime(local)) local = local.AddHours(1);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone), TimeSpan.Zero);
    }
}
