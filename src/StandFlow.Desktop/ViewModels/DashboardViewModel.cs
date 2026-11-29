using System.Globalization;
using System.Windows.Media;
using System.Windows.Threading;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

using StandFlow.Application.Profiles;
using StandFlow.Application.Settings;
using StandFlow.Application.Sessions;
using StandFlow.Desktop.Resources;
using StandFlow.Desktop.Services;
using StandFlow.Desktop.Views.Pages;
using StandFlow.Domain;
using StandFlow.Domain.Statistics;
using StandFlow.Domain.Time;
using StandFlow.Domain.Timer;

namespace StandFlow.Desktop.ViewModels;

/// <summary>
/// Dashboard (§7). <see cref="SessionService.Current"/> solo se reconstruye en comandos y checkpoints (≤ 60 s), así que
/// el reloj se extrapola: mientras corre (Running o AwaitingConfirmation) el activo mostrado es el de la vista más el
/// tiempo monotónico transcurrido desde que se observó. El reloj se refresca cada 1 s solo con la página visible;
/// totales y línea temporal se recalculan en cada <see cref="SessionService.Changed"/> y cada 30 s.
/// </summary>
public sealed partial class DashboardViewModel : SectionViewModel
{
    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(1);
    private const int TotalsEveryTicks = 30;

    private readonly SessionService _session;
    private readonly DialogService _dialogs;
    private readonly UiDispatcher _ui;
    private readonly IClock _clock;
    private readonly ProfileService _profiles;
    private readonly NavigationService _navigation;
    private readonly ILogger<DashboardViewModel> _logger;

    // Última vista de la sesión (la de mayor Sequence). Se escribe desde el hilo de Changed, bajo _viewLock.
    private readonly Lock _viewLock = new();
    private SessionSnapshotView _view = SessionSnapshotView.Empty;

    private DispatcherTimer? _timer;
    private object? _owner;
    private bool _visible;
    private bool _recoveryDismissed;
    private bool _updatingRecovery;
    private int _ticks;
    private TimerState? _lastState;
    private ActivityType? _lastActivity;
    private bool _lastMovementEnabled = true;

    public DashboardViewModel(SessionService session, DialogService dialogs, UiDispatcher ui, IClock clock,
        ProfileService profiles, NavigationService navigation, ILogger<DashboardViewModel> logger)
        : base(Strings.NavDashboard, Strings.DashboardDescription)
    {
        _session = session;
        _dialogs = dialogs;
        _ui = ui;
        _clock = clock;
        _profiles = profiles;
        _navigation = navigation;
        _logger = logger;
        _greeting = GreetingText();

        InitialActivities =
        [
            new(ActivityType.Sitting, Strings.ActivitySitting),
            new(ActivityType.Standing, Strings.ActivityStanding),
            new(ActivityType.Movement, Strings.ActivityMovement),
        ];
        _selectedInitialActivity = InitialActivities[0];

        // Singleton con la misma vida que la sesión: la suscripción es permanente y solo guarda la vista (barato);
        // el trabajo de UI se hace solo con la página adjunta. Se suscribe antes de leer Current para no perder
        // una publicación intermedia (Observe descarta la más vieja).
        _session.Changed += OnSessionChanged;
        Observe(_session.Current);
        Refresh();
    }

    public IReadOnlyList<Option<ActivityType>> InitialActivities { get; }

    public string SwitchToSittingName { get; } = Strings.Format(Strings.DashboardSwitchToFormat, Strings.ActivitySitting);

    public string SwitchToStandingName { get; } = Strings.Format(Strings.DashboardSwitchToFormat, Strings.ActivityStanding);

    public string SwitchToMovementName { get; } = Strings.Format(Strings.DashboardSwitchToFormat, Strings.ActivityMovement);

    [ObservableProperty] private Option<ActivityType> _selectedInitialActivity;

    // Encabezado.
    [ObservableProperty] private string _greeting;
    [ObservableProperty] private string _routineText = "";

    // Iconos y próximas actividades (solo presentación).
    [ObservableProperty] private Wpf.Ui.Controls.SymbolRegular _currentSymbol = Wpf.Ui.Controls.SymbolRegular.Laptop24;
    [ObservableProperty] private Wpf.Ui.Controls.SymbolRegular _nextSymbol = Wpf.Ui.Controls.SymbolRegular.Laptop24;
    [ObservableProperty] private Brush _nextBrush = Brushes.Gray;
    [ObservableProperty] private IReadOnlyList<UpcomingItem> _upcomingActivities = [];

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
    [ObservableProperty] private string _sittingShareText = "";
    [ObservableProperty] private string _standingShareText = "";
    [ObservableProperty] private string _movementShareText = "";
    [ObservableProperty] private bool _hasGoal;
    [ObservableProperty] private string _goalText = "";
    [ObservableProperty] private string _goalDetailText = "";
    [ObservableProperty] private string _goalPercentText = "";
    [ObservableProperty] private double _goalProgress;
    // Objetivo de movimiento: la fila solo se muestra con un objetivo configurado (0 = sin objetivo).
    [ObservableProperty] private bool _hasMovementGoal;
    [ObservableProperty] private string _movementGoalText = "";
    [ObservableProperty] private string _movementGoalDetailText = "";
    [ObservableProperty] private string _movementGoalPercentText = "";
    [ObservableProperty] private double _movementGoalProgress;
    [ObservableProperty] private IReadOnlyList<TimelineBlock> _timelineBlocks = [];
    [ObservableProperty] private DateTime _timelineStart;
    [ObservableProperty] private DateTime _timelineEnd;
    [ObservableProperty] private string _timelineStartText = "";
    [ObservableProperty] private string _timelineEndText = "";
    [ObservableProperty] private string _timelineSpanText = "";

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
        // El nombre puede haber cambiado en Configuración desde la última vez que se vio la página.
        Greeting = GreetingText();
        Refresh();
        SyncTimer();
        _ = LoadRoutineAsync();
    }

    /// <summary>Nombre de la rutina activa (puede haber cambiado en Rutinas desde la última vez que se vio la página).</summary>
    private async Task LoadRoutineAsync()
    {
        try
        {
            var profile = await _profiles.GetActiveAsync();
            RoutineText = Strings.Format(Strings.RoutinePillFormat, ProfileNames.Display(profile));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo leer la rutina activa para el encabezado.");
        }
    }

    [RelayCommand]
    private void OpenRoutines() => _navigation.Navigate(typeof(RoutinesPage));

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
        Observe(_session.Current);
        _ui.Post(() =>
        {
            if (_owner is not null) Refresh();
        });
    }

    /// <summary>Guarda la vista si es más nueva que la ya vista (dos Changed pueden llegar desordenados).</summary>
    private void Observe(SessionSnapshotView view)
    {
        lock (_viewLock)
        {
            if (view.Sequence >= _view.Sequence) _view = view;
        }
    }

    private SessionSnapshotView View
    {
        get
        {
            lock (_viewLock) return _view;
        }
    }

    private void Refresh()
    {
        UpdateClock();
        UpdateToday();
        UpdateBanners();
    }

    private void UpdateClock()
    {
        var v = View;
        var e = v.Engine;
        var live = LiveExtrapolator.Extrapolate(v, _clock);
        var durations = _session.Durations;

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

        RemainingText = live.Overtime > TimeSpan.Zero
            ? "+" + Clock(live.Overtime, ceiling: false)
            : Clock(live.Remaining, ceiling: true);
        TimerCaption = e.State switch
        {
            TimerState.Paused => Strings.CaptionPaused,
            _ when live.Overtime > TimeSpan.Zero => Strings.CaptionOvertime,
            _ => Strings.CaptionRemaining,
        };
        TimerAutomationName = IsIdle ? "" : Strings.Format(Strings.DashboardTimerFormat, CurrentActivityText, RemainingText, TimerCaption);
        Progress = live.Progress;
        ActivityBrush = BrushFor(e.State == TimerState.Paused ? null : e.Current);

        var movementEnabled = durations.MovementEnabled;
        MovementEnabled = movementEnabled;
        MovementTooltip = movementEnabled ? null : Strings.DashboardMovementDisabled;

        CurrentSymbol = SymbolFor(e.Current);
        NextSymbol = SymbolFor(e.Next);
        NextBrush = BrushFor(e.Next);
        UpdateUpcoming(e.Next, movementEnabled, durations);

        if (_lastState != e.State || _lastActivity != e.Current || _lastMovementEnabled != movementEnabled)
        {
            _lastState = e.State;
            _lastActivity = e.Current;
            _lastMovementEnabled = movementEnabled;
            NotifyCommands();
        }
    }

    /// <summary>
    /// Actividades que siguen a la actual (la próxima y la que viene después). Solo se reasigna si cambió algo visible,
    /// para no repintar la lista en cada tick de 1 s.
    /// </summary>
    private void UpdateUpcoming(ActivityType? next, bool movementEnabled, RoutineDurations durations)
    {
        List<UpcomingItem> items = [];
        if (next is { } first)
        {
            var then = ActivityCycle.Next(first, movementEnabled);
            items.Add(UpcomingFor(first, durations, isLast: false));
            items.Add(UpcomingFor(then, durations, isLast: true));
        }

        if (!UpcomingActivities.SequenceEqual(items)) UpcomingActivities = items;
    }

    private static UpcomingItem UpcomingFor(ActivityType type, RoutineDurations durations, bool isLast) =>
        new(ActivityName(type), Strings.Format(Strings.MinutesFormat, WholeMinutes(durations.For(type))),
            SymbolFor(type), BrushFor(type), isLast);

    private void UpdateToday()
    {
        var v = View;
        var live = LiveExtrapolator.Extrapolate(v, _clock);

        TodaySittingText = LongDuration(live.TodaySitting);
        TodayStandingText = LongDuration(live.TodayStanding);
        TodayMovementText = LongDuration(live.TodayMovement);

        var total = live.TodaySitting + live.TodayStanding + live.TodayMovement;
        SittingShareText = ShareText(live.TodaySitting, total);
        StandingShareText = ShareText(live.TodayStanding, total);
        MovementShareText = ShareText(live.TodayMovement, total);

        HasGoal = v.StandingGoal > TimeSpan.Zero;
        GoalText = HasGoal
            ? Strings.Format(Strings.GoalFormat, (int)live.TodayStanding.TotalMinutes, WholeMinutes(v.StandingGoal))
            : Strings.GoalNone;
        GoalDetailText = HasGoal
            ? Strings.Format(Strings.GoalDetailFormat, LongDuration(live.TodayStanding), LongDuration(v.StandingGoal))
            : Strings.GoalNone;
        GoalPercentText = HasGoal ? Strings.Format(Strings.StatComplianceFormat, Math.Round(live.GoalProgress * 100)) : "";
        GoalProgress = live.GoalProgress;

        HasMovementGoal = v.MovementGoal > TimeSpan.Zero;
        MovementGoalText = HasMovementGoal
            ? Strings.Format(Strings.GoalFormat, (int)live.TodayMovement.TotalMinutes, WholeMinutes(v.MovementGoal))
            : "";
        MovementGoalDetailText = HasMovementGoal
            ? Strings.Format(Strings.GoalDetailFormat, LongDuration(live.TodayMovement), LongDuration(v.MovementGoal))
            : "";
        MovementGoalPercentText = HasMovementGoal
            ? Strings.Format(Strings.StatComplianceFormat, Math.Round(live.MovementGoalProgress * 100))
            : "";
        MovementGoalProgress = live.MovementGoalProgress;

        UpdateTimeline(live.TodaySegments);
    }

    private void UpdateTimeline(IReadOnlyList<SegmentRecord> segments)
    {
        var now = _clock.UtcNow;
        var zone = _clock.LocalZone;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        var settings = _session.Settings;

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
        TimelineSpanText = LongDuration(end - start);
    }

    private void UpdateBanners()
    {
        var v = View;
        EndPromptVisible = v.EndPromptActive;
        SnoozeText = Strings.Format(Strings.ActionSnoozeFormat, _session.Settings.SnoozeMinutes);

        var message = _recoveryDismissed ? null : RecoveryText(v.LastRecovery, _session.LastRecoveryAtUtc);
        _updatingRecovery = true;
        try
        {
            RecoveryMessage = message ?? "";
            HasRecovery = message is not null;
        }
        finally { _updatingRecovery = false; }
    }

    // El usuario cierra el InfoBar de recuperación con su botón (IsOpen TwoWay): no vuelve a mostrarse.
    partial void OnHasRecoveryChanged(bool value)
    {
        if (!value && !_updatingRecovery) _recoveryDismissed = true;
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
        HasDay && View.Engine.Current != t && (t != ActivityType.Movement || MovementEnabled);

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

    private static Brush BrushFor(ActivityType? t) =>
        System.Windows.Application.Current.TryFindResource(t switch
        {
            ActivityType.Sitting => "SittingBrush",
            ActivityType.Standing => "StandingBrush",
            ActivityType.Movement => "MovementBrush",
            _ => "PausedBrush",
        }) as Brush ?? Brushes.Gray;

    private static string ActivityName(ActivityType t) => NotificationComposer.ActivityName(t);

    /// <summary>Icono de la actividad (sentado, de pie, caminando).</summary>
    private static Wpf.Ui.Controls.SymbolRegular SymbolFor(ActivityType? t) => t switch
    {
        ActivityType.Standing => Wpf.Ui.Controls.SymbolRegular.Accessibility24,
        ActivityType.Movement => Wpf.Ui.Controls.SymbolRegular.PersonWalking24,
        _ => Wpf.Ui.Controls.SymbolRegular.Laptop24,
    };

    /// <summary>Saludo con el nombre configurado o, si no hay, el del usuario de Windows.</summary>
    private string GreetingText() =>
        Strings.Format(Strings.DashboardGreetingFormat, GreetingName.Resolve(_session.Settings.DisplayName, Environment.UserName));

    private static string ShareText(TimeSpan part, TimeSpan total) =>
        Strings.Format(Strings.ShareOfTimeFormat, total > TimeSpan.Zero ? Math.Round(part / total * 100) : 0);

    /// <summary>"2 h 05 min"; por debajo de una hora solo "15 min".</summary>
    private static string LongDuration(TimeSpan t)
    {
        var minutes = (long)Math.Floor(Math.Max(0, t.TotalMinutes));
        return minutes >= 60
            ? Strings.Format(Strings.DurationLongHoursFormat, minutes / 60, minutes % 60)
            : Strings.Format(Strings.MinutesFormat, minutes);
    }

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
