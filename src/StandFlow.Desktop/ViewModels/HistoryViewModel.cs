using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Media;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

using StandFlow.Application.History;
using StandFlow.Application.Sessions;
using StandFlow.Desktop.Resources;
using StandFlow.Desktop.Services;
using StandFlow.Domain;
using StandFlow.Domain.Statistics;
using StandFlow.Domain.Time;

namespace StandFlow.Desktop.ViewModels;

/// <summary>Fila de solo lectura del historial; los valores crudos sirven para ordenar las columnas.</summary>
public sealed class HistoryRow
{
    public HistoryRow(SegmentRecord record, TimeZoneInfo zone)
    {
        Record = record;
        StartLocal = TimeZoneInfo.ConvertTime(record.StartUtc, zone).DateTime;
        EndLocal = TimeZoneInfo.ConvertTime(record.EndUtc, zone).DateTime;
        ActivityName = record.Type switch
        {
            ActivityType.Sitting => Strings.ActivitySitting,
            ActivityType.Standing => Strings.ActivityStanding,
            _ => Strings.ActivityMovement,
        };
        var key = record.Type switch
        {
            ActivityType.Sitting => "SittingBrush",
            ActivityType.Standing => "StandingBrush",
            _ => "MovementBrush",
        };
        ActivityBrush = System.Windows.Application.Current.TryFindResource(key) as Brush ?? Brushes.Gray;
        StatusText = record.Status switch
        {
            SegmentStatus.Completed => Strings.StatusCompleted,
            SegmentStatus.EndedEarly => Strings.StatusEndedEarly,
            SegmentStatus.Skipped => Strings.StatusSkipped,
            SegmentStatus.Interrupted => Strings.StatusInterrupted,
            _ => Strings.StatusInProgress,
        };
        ReasonText = record.EndReason switch
        {
            EndReason.PlannedTransition => Strings.ReasonPlannedTransition,
            EndReason.AutoTransition => Strings.ReasonAutoTransition,
            EndReason.Skip => Strings.ReasonSkip,
            EndReason.ManualSwitch => Strings.ReasonManualSwitch,
            EndReason.Reset => Strings.ReasonReset,
            EndReason.DayEnded => Strings.ReasonDayEnded,
            EndReason.DayAutoEnded => Strings.ReasonDayAutoEnded,
            EndReason.RecoveredAfterCrash => Strings.ReasonRecoveredAfterCrash,
            _ => "",
        };
        EditedText = record.IsManuallyEdited ? Strings.YesText : Strings.NoText;
    }

    public SegmentRecord Record { get; }

    /// <summary>Nombre accesible de la fila (lo usa UI Automation).</summary>
    public override string ToString() =>
        $"{ActivityName} {DateText} {StartText} {EndText} {StatusText} {EditedText}";

    public DateTime StartLocal { get; }

    public DateTime EndLocal { get; }

    public string DateText => StartLocal.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    public string StartText => StartLocal.ToString("HH:mm:ss", CultureInfo.InvariantCulture);

    public string EndText => EndLocal.ToString("HH:mm:ss", CultureInfo.InvariantCulture);

    public string ActivityName { get; }

    public Brush ActivityBrush { get; }

    public int PlannedSeconds => Record.PlannedSeconds;

    public int ActualSeconds => Record.ActualSeconds;

    public int PausedSeconds => Record.PausedSeconds;

    public string PlannedText => Hms(Record.PlannedSeconds);

    public string ActualText => Hms(Record.ActualSeconds);

    public string PausedText => Hms(Record.PausedSeconds);

    public string StatusText { get; }

    public string ReasonText { get; }

    public string EditedText { get; }

    public bool IsEdited => Record.IsManuallyEdited;

    /// <summary>El segmento en curso no se edita ni se elimina.</summary>
    public bool CanModify => Record.Status != SegmentStatus.InProgress;

    /// <summary>"m:ss", o "h:mm:ss" desde la hora.</summary>
    private static string Hms(int seconds) => TimeSpan.FromSeconds(Math.Max(0, seconds)).ToString(seconds >= 3600 ? "h':'mm':'ss" : "m':'ss", CultureInfo.InvariantCulture);
}

/// <summary>
/// Historial (§7): segmentos por rango de fechas, edición y borrado. Las llamadas a Application pasan por
/// <see cref="Background"/>. Se refresca con <see cref="HistoryService.Changed"/> y (con tope) con
/// <see cref="SessionService.Changed"/> solo mientras la página está adjunta.
/// </summary>
public sealed partial class HistoryViewModel : SectionViewModel
{
    private static readonly TimeSpan SessionRefreshInterval = TimeSpan.FromSeconds(5);

    private readonly HistoryService _history;
    private readonly SessionService _session;
    private readonly DialogService _dialogs;
    private readonly UiDispatcher _ui;
    private readonly IClock _clock;
    private readonly ILogger<HistoryViewModel> _logger;
    private readonly RefreshThrottle _throttle;

    private bool _attached;
    private bool _visible = true;
    private int _version;

    public HistoryViewModel(
        HistoryService history,
        SessionService session,
        DialogService dialogs,
        UiDispatcher ui,
        IClock clock,
        ILogger<HistoryViewModel> logger) : base(Strings.NavHistory, Strings.HistoryDescription)
    {
        _history = history;
        _session = session;
        _dialogs = dialogs;
        _ui = ui;
        _clock = clock;
        _logger = logger;
        _throttle = new RefreshThrottle(SessionRefreshInterval, () => _ = LoadAsync(silent: true));

        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.UtcNow, clock.LocalZone).DateTime);
        _toDate = today.ToDateTime(TimeOnly.MinValue);
        _fromDate = today.AddDays(-6).ToDateTime(TimeOnly.MinValue);
    }

    public ObservableCollection<HistoryRow> Rows { get; } = [];

    [ObservableProperty] private DateTime? _fromDate;
    [ObservableProperty] private DateTime? _toDate;
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _isEmpty;
    [ObservableProperty] private bool _hasError;
    [ObservableProperty] private string _errorMessage = "";
    [ObservableProperty] private bool _hasNotice;
    [ObservableProperty] private string _noticeMessage = "";

    partial void OnFromDateChanged(DateTime? value) => Reload();

    partial void OnToDateChanged(DateTime? value) => Reload();

    private void Reload()
    {
        if (_attached && _visible) _ = LoadAsync(silent: false);
    }

    /// <summary>Se llama desde <c>Loaded</c> de la página: suscribe y carga. Idempotente.</summary>
    public async Task AttachAsync(bool shown)
    {
        if (_attached) return;
        _attached = true;
        _visible = shown;
        _history.Changed += OnHistoryChanged;
        _session.Changed += OnSessionChanged;
        if (shown) await LoadAsync(silent: false);
    }

    /// <summary>
    /// La página informa si se ve (página visible y ventana ni oculta en la bandeja ni minimizada). Oculta no se
    /// consulta nada; al volver a verse se recarga una vez.
    /// </summary>
    public void SetVisible(bool visible)
    {
        if (_visible == visible) return;
        _visible = visible;
        if (!visible)
        {
            _throttle.Cancel();
            return;
        }

        if (_attached) _ = LoadAsync(silent: true);
    }

    /// <summary>Se llama desde <c>Unloaded</c>: evita fugas de suscripción a servicios singleton.</summary>
    public void Detach()
    {
        if (!_attached) return;
        _attached = false;
        _history.Changed -= OnHistoryChanged;
        _session.Changed -= OnSessionChanged;
        _throttle.Cancel();
        _version++;
    }

    private void OnHistoryChanged(object? sender, EventArgs e) => _ui.Post(() =>
    {
        if (_attached && _visible) _ = LoadAsync(silent: true);
    });

    private void OnSessionChanged(object? sender, EventArgs e) => _ui.Post(() =>
    {
        if (_attached && _visible) _throttle.Request();
    });

    private async Task LoadAsync(bool silent)
    {
        if (FromDate is not { } f || ToDate is not { } t)
            {
                _version++;
                IsLoading = false;
                ShowError(Strings.InvalidDates);
                return;
            }

        var from = DateOnly.FromDateTime(f);
        var to = DateOnly.FromDateTime(t);
        if (from > to)
        {
            _version++;
            IsLoading = false;
            ShowError(Strings.InvalidRange);
            return;
        }

        var version = ++_version;
        if (!silent) IsLoading = true;
        try
        {
            var records = await Background.RunAsync(() => _history.GetAsync(from, to));
            if (version != _version) return;
            HasError = false;
            ErrorMessage = "";
            var zone = _clock.LocalZone;
            // Más reciente primero; el orden elegido por el usuario en la grilla se conserva al reponer las filas.
            var rows = records.OrderByDescending(r => r.StartUtc).Select(r => new HistoryRow(r, zone)).ToList();
            Rows.Clear();
            foreach (var row in rows) Rows.Add(row);
            IsEmpty = rows.Count == 0;
        }
        catch (Exception ex)
        {
            if (version != _version) return;
            _logger.LogError(ex, "Error al cargar el historial.");
            ShowError(Strings.LoadFailed);
        }
        finally
        {
            if (version == _version) IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task EditAsync(HistoryRow? row)
    {
        if (row is null || !row.CanModify) return;
        ClearFeedback();
        var model = new SegmentEditModel(row.Record, _clock.LocalZone, _clock.UtcNow);
        while (true)
        {
            if (!await _dialogs.ShowSegmentEditAsync(model)) return;
            var edit = model.TryBuild();
            if (edit is null)
            {
                model.ErrorMessage = Strings.EditInvalidDateTime;
                continue;
            }

            EditError error;
            try
            {
                error = await Background.RunAsync(() => _history.EditAsync(edit));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al editar el registro {Id}.", edit.Id);
                ShowError(Strings.ErrorSaveFailed);
                return;
            }

            if (error == EditError.None)
            {
                Notice(Strings.EditedNotice);
                return;
            }

            if (error is EditError.NotFound or EditError.InProgress)
            {
                // El registro ya no es editable: se avisa en la página y se refresca la lista.
                ShowError(SegmentEditModel.Describe(error));
                await LoadAsync(silent: true);
                return;
            }

            model.ErrorMessage = SegmentEditModel.Describe(error);
        }
    }

    [RelayCommand]
    private async Task DeleteAsync(HistoryRow? row)
    {
        if (row is null || !row.CanModify) return;
        ClearFeedback();
        var confirmed = await _dialogs.ConfirmAsync(
            Strings.HistoryDeleteTitle,
            Strings.Format(Strings.HistoryDeleteMessageFormat, row.ActivityName, $"{row.DateText} {row.StartText}"),
            Strings.DeleteConfirm,
            Strings.DeleteCancel);
        if (!confirmed) return;

        try
        {
            var error = await Background.RunAsync(() => _history.DeleteAsync(row.Record.Id));
            if (error == EditError.None)
            {
                Notice(Strings.DeletedNotice);
                return;
            }

            ShowError(SegmentEditModel.Describe(error));
            await LoadAsync(silent: true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al eliminar el registro {Id}.", row.Record.Id);
            ShowError(Strings.ErrorSaveFailed);
        }
    }

    private void ClearFeedback()
    {
        HasError = false;
        ErrorMessage = "";
        HasNotice = false;
        NoticeMessage = "";
    }

    private void ShowError(string message)
    {
        HasNotice = false;
        ErrorMessage = message;
        HasError = true;
    }

    private void Notice(string message)
    {
        HasError = false;
        NoticeMessage = message;
        HasNotice = true;
    }
}
