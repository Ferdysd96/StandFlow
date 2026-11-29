using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Microsoft.Extensions.Logging;

using Wpf.Ui.Controls;

using StandFlow.Application.Sessions;
using StandFlow.Desktop.Hosting;
using StandFlow.Desktop.Resources;
using StandFlow.Desktop.Services;
using StandFlow.Desktop.Views.Pages;
using StandFlow.Domain;
using StandFlow.Domain.Time;
using StandFlow.Domain.Timer;

namespace StandFlow.Desktop.Tray;

/// <summary>
/// Estado y comandos del menú de la bandeja (§9). <see cref="Refresh"/> toma la vista de la sesión (llamar en el
/// hilo de UI tras <c>SessionService.Changed</c>); <see cref="Tick"/> recalcula el restante entre cambios.
/// </summary>
public sealed partial class TrayViewModel : ObservableObject
{
    private readonly SessionService _session;
    private readonly NavigationService _navigation;
    private readonly AppLifetime _lifetime;
    private readonly IClock _clock;
    private readonly ILogger<TrayViewModel> _logger;

    private EngineView _view = EngineView.Idle;
    private long _viewAt;

    public TrayViewModel(SessionService session, NavigationService navigation, AppLifetime lifetime, IClock clock,
        ILogger<TrayViewModel> logger)
    {
        _session = session;
        _navigation = navigation;
        _lifetime = lifetime;
        _clock = clock;
        _logger = logger;
        Update();
    }

    [ObservableProperty]
    public partial string Header { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string Remaining { get; private set; } = string.Empty;

    /// <summary>False sin jornada: el menú oculta la línea de restante.</summary>
    [ObservableProperty]
    public partial bool HasRemaining { get; private set; }

    [ObservableProperty]
    public partial string PauseResumeLabel { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial SymbolRegular PauseResumeSymbol { get; private set; } = SymbolRegular.Pause24;

    [ObservableProperty]
    public partial string ToolTip { get; private set; } = string.Empty;

    /// <summary>Actividad que colorea el icono; null = gris (pausa o sin jornada).</summary>
    [ObservableProperty]
    public partial ActivityType? IconActivity { get; private set; }

    /// <summary>Toma la última vista publicada por la sesión.</summary>
    public void Refresh()
    {
        _view = _session.Current.Engine;
        _viewAt = _clock.MonotonicTimestamp;
        Update();
    }

    /// <summary>Recalcula el restante con el tiempo transcurrido desde la última vista.</summary>
    public void Tick() => Update();

    private void Update()
    {
        var v = _view;
        var name = v.Current is { } current ? NotificationComposer.ActivityName(current) : string.Empty;
        switch (v.State)
        {
            case TimerState.Running:
                var left = v.Remaining - _clock.Between(_viewAt, _clock.MonotonicTimestamp);
                Header = name;
                Remaining = FormatRemaining(left);
                IconActivity = v.Current;
                break;
            case TimerState.AwaitingConfirmation:
                Header = name;
                Remaining = v.Next is { } next
                    ? Strings.Format(Strings.TrayAwaitingFormat, NotificationComposer.ActivityName(next))
                    : string.Empty;
                IconActivity = v.Current;
                break;
            case TimerState.Paused:
                Header = Strings.Format(Strings.TrayPausedFormat, name);
                Remaining = FormatRemaining(v.Remaining);
                IconActivity = null;
                break;
            default:
                Header = Strings.TrayIdle;
                Remaining = string.Empty;
                IconActivity = null;
                break;
        }

        HasRemaining = Remaining.Length > 0;
        var paused = v.State == TimerState.Paused;
        PauseResumeLabel = paused ? Strings.TrayResume : Strings.TrayPause;
        PauseResumeSymbol = paused ? SymbolRegular.Play24 : SymbolRegular.Pause24;
        ToolTip = Remaining.Length == 0 ? Header : Strings.Format(Strings.TrayTooltipFormat, Header, Remaining);
        PauseResumeCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
    }

    private static string FormatRemaining(TimeSpan left)
    {
        var minutes = left <= TimeSpan.Zero ? 0 : (int)Math.Ceiling(left.TotalMinutes);
        return Strings.Format(Strings.TrayRemainingFormat, minutes);
    }

    private bool HasDay() => _view.State != TimerState.Idle;

    [RelayCommand(CanExecute = nameof(HasDay))]
    private Task PauseResumeAsync() =>
        RunAsync(_view.State == TimerState.Paused ? _session.ResumeAsync : _session.PauseAsync, "pausar/reanudar");

    [RelayCommand(CanExecute = nameof(HasDay))]
    private Task NextAsync() => RunAsync(_session.SkipAsync, "siguiente actividad");

    [RelayCommand]
    private void OpenDashboard() => _navigation.Navigate(typeof(DashboardPage));

    [RelayCommand]
    private void OpenSettings() => _navigation.Navigate(typeof(SettingsPage));

    [RelayCommand]
    private void OpenSponsor()
    {
        try
        {
            ProjectLinks.Open(ProjectLinks.Sponsor);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo abrir la página de patrocinio desde la bandeja.");
        }
    }

    [RelayCommand]
    private Task ExitAsync() => _lifetime.RequestExitAsync();

    private async Task RunAsync(Func<Task> command, string name)
    {
        try
        {
            await Background.RunAsync(command);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al ejecutar '{Command}' desde la bandeja.", name);
        }
    }
}
