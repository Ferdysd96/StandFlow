using System.Globalization;
using System.IO;
using System.Windows.Media;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using LiveChartsCore.SkiaSharpView.Painting.Effects;
using Microsoft.Extensions.Logging;
using SkiaSharp;
using Wpf.Ui;
using Wpf.Ui.Controls;

using StandFlow.Application.Export;
using StandFlow.Application.History;
using StandFlow.Application.Sessions;
using StandFlow.Application.Statistics;
using StandFlow.Desktop.Resources;
using StandFlow.Desktop.Services;
using StandFlow.Domain;
using StandFlow.Domain.Policies;
using StandFlow.Domain.Statistics;
using StandFlow.Domain.Time;

namespace StandFlow.Desktop.ViewModels;

/// <summary>
/// Estadísticas (§7): tarjetas, tres gráficos LiveCharts2 y exportación CSV del rango. Las llamadas a Application pasan
/// por <see cref="Background"/>; se refresca con <see cref="HistoryService.Changed"/> y (con tope de una vez cada pocos
/// segundos) <see cref="SessionService.Changed"/> solo mientras la página está adjunta.
/// </summary>
public sealed partial class StatisticsViewModel : SectionViewModel
{
    private static readonly TimeSpan SessionRefreshInterval = TimeSpan.FromSeconds(5);

    private readonly StatisticsService _stats;
    private readonly HistoryService _history;
    private readonly SessionService _session;
    private readonly DialogService _dialogs;
    private readonly ISnackbarService _snackbar;
    private readonly UiDispatcher _ui;
    private readonly IClock _clock;
    private readonly LanguageService _language;
    private readonly ILogger<StatisticsViewModel> _logger;
    private readonly RefreshThrottle _throttle;

    private bool _attached;
    private bool _visible = true;
    private int _version;
    private StatisticsResult? _result;
    private int _goalMinutes;

    // Pinceles dependientes del tema (los fija la página con ApplyTheme).
    private SKColor _textColor = SKColors.Black;
    private SKColor _gridColor = new(128, 128, 128, 60);
    private SKColor _goalColor = SKColors.Gray;

    public StatisticsViewModel(
        StatisticsService stats,
        HistoryService history,
        SessionService session,
        DialogService dialogs,
        ISnackbarService snackbar,
        UiDispatcher ui,
        IClock clock,
        LanguageService language,
        ILogger<StatisticsViewModel> logger) : base(Strings.NavStatistics, Strings.StatisticsDescription)
    {
        _language = language;
        _stats = stats;
        _history = history;
        _session = session;
        _dialogs = dialogs;
        _snackbar = snackbar;
        _ui = ui;
        _clock = clock;
        _logger = logger;
        _throttle = new RefreshThrottle(SessionRefreshInterval, () => _ = LoadAsync(silent: true));

        Periods =
        [
            new(StatsPeriod.Today, Strings.PeriodToday),
            new(StatsPeriod.Yesterday, Strings.PeriodYesterday),
            new(StatsPeriod.ThisWeek, Strings.PeriodThisWeek),
            new(StatsPeriod.PreviousWeek, Strings.PeriodPreviousWeek),
            new(StatsPeriod.ThisMonth, Strings.PeriodThisMonth),
            new(StatsPeriod.PreviousMonth, Strings.PeriodPreviousMonth),
            new(StatsPeriod.Custom, Strings.PeriodCustom),
        ];
        _selectedPeriod = Periods[2];
        var today = Today();
        _toDate = today.ToDateTime(TimeOnly.MinValue);
        _fromDate = today.AddDays(-6).ToDateTime(TimeOnly.MinValue);

        StackedXAxes = [NewDayAxis()];
        TrendXAxes = [NewDayAxis()];
        StackedYAxes = [NewMinutesAxis()];
        TrendYAxes = [NewMinutesAxis()];
        ApplyAxisPaints();
    }

    public IReadOnlyList<Option<StatsPeriod>> Periods { get; }

    // Filtros.
    [ObservableProperty] private Option<StatsPeriod> _selectedPeriod;
    [ObservableProperty] private DateTime? _fromDate;
    [ObservableProperty] private DateTime? _toDate;
    [ObservableProperty] private string _rangeText = "";

    // Estado.
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _hasError;
    [ObservableProperty] private string _errorMessage = "";
    [ObservableProperty] private bool _hasData;

    // Tarjetas.
    [ObservableProperty] private string _sittingText = "";
    [ObservableProperty] private string _standingText = "";
    [ObservableProperty] private string _movementText = "";
    [ObservableProperty] private string _avgSittingText = "";
    [ObservableProperty] private string _avgStandingText = "";
    [ObservableProperty] private string _avgMovementText = "";
    [ObservableProperty] private string _goalsText = "";
    [ObservableProperty] private string _completedText = "";
    [ObservableProperty] private string _skippedText = "";
    [ObservableProperty] private string _complianceText = "";

    // Gráficos.
    [ObservableProperty] private ISeries[] _stackedSeries = [];
    [ObservableProperty] private ISeries[] _distributionSeries = [];
    [ObservableProperty] private ISeries[] _trendSeries = [];

    public Axis[] StackedXAxes { get; }

    public Axis[] StackedYAxes { get; }

    public Axis[] TrendXAxes { get; }

    public Axis[] TrendYAxes { get; }

    public bool IsCustom => SelectedPeriod.Value == StatsPeriod.Custom;

    partial void OnSelectedPeriodChanged(Option<StatsPeriod> value)
    {
        OnPropertyChanged(nameof(IsCustom));
        Reload();
    }

    partial void OnFromDateChanged(DateTime? value)
    {
        if (IsCustom) Reload();
    }

    partial void OnToDateChanged(DateTime? value)
    {
        if (IsCustom) Reload();
    }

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
        var period = SelectedPeriod.Value;
        DateOnly? from = null, to = null;
        if (period == StatsPeriod.Custom)
        {
            if (FromDate is not { } f || ToDate is not { } t)
            {
                _version++;
                IsLoading = false;
                ShowError(Strings.InvalidDates);
                return;
            }

            from = DateOnly.FromDateTime(f);
            to = DateOnly.FromDateTime(t);
            if (from > to)
            {
                _version++;
                IsLoading = false;
                ShowError(Strings.InvalidRange);
                return;
            }
        }

        var version = ++_version;
        if (!silent) IsLoading = true;
        try
        {
            var result = await Background.RunAsync(() => _stats.GetAsync(period, from, to));
            if (version != _version) return;
            _goalMinutes = _session.Settings.DailyStandingGoalMinutes;
            _result = result;
            HasError = false;
            ErrorMessage = "";
            ApplyResult(result);
        }
        catch (Exception ex)
        {
            if (version != _version) return;
            _logger.LogError(ex, "Error al calcular las estadísticas.");
            ShowError(Strings.LoadFailed);
        }
        finally
        {
            if (version == _version) IsLoading = false;
        }
    }

    private void ShowError(string message)
    {
        ErrorMessage = message;
        HasError = true;
    }

    private void ApplyResult(StatisticsResult r)
    {
        RangeText = r.From == r.To
            ? FormatDate(r.From)
            : Strings.Format("{0} – {1}", FormatDate(r.From), FormatDate(r.To));
        SittingText = Hm(r.TotalSitting);
        StandingText = Hm(r.TotalStanding);
        MovementText = Hm(r.TotalMovement);
        AvgSittingText = Hm(r.AvgSitting);
        AvgStandingText = Hm(r.AvgStanding);
        AvgMovementText = Hm(r.AvgMovement);
        GoalsText = Strings.Format(Strings.StatGoalsMetFormat, r.GoalsMet, r.DaysWithActivity);
        CompletedText = r.Completed.ToString(CultureInfo.CurrentCulture);
        SkippedText = r.Skipped.ToString(CultureInfo.CurrentCulture);
        ComplianceText = Strings.Format(Strings.StatComplianceFormat, r.CompliancePercent);
        HasData = r.DaysWithActivity > 0 || r.Completed + r.Skipped + r.EndedEarly > 0;
        BuildCharts(r);
        ExportCsvCommand.NotifyCanExecuteChanged();
    }

    // ---- Gráficos ----

    private void BuildCharts(StatisticsResult r)
    {
        var dayPattern = ShortDayMonthPattern(CultureInfo.CurrentCulture);
        var labels = r.Days.Select(d => d.Date.ToString(dayPattern, CultureInfo.CurrentCulture)).ToArray();
        StackedXAxes[0].Labels = labels;
        TrendXAxes[0].Labels = labels;

        StackedSeries =
        [
            Column(Strings.ActivitySitting, "SittingColor", r.Days.Select(d => Minutes(d.Sitting))),
            Column(Strings.ActivityStanding, "StandingColor", r.Days.Select(d => Minutes(d.Standing))),
            Column(Strings.ActivityMovement, "MovementColor", r.Days.Select(d => Minutes(d.Movement))),
        ];

        DistributionSeries =
        [
            Pie(Strings.ActivitySitting, "SittingColor", Minutes(r.TotalSitting)),
            Pie(Strings.ActivityStanding, "StandingColor", Minutes(r.TotalStanding)),
            Pie(Strings.ActivityMovement, "MovementColor", Minutes(r.TotalMovement)),
        ];

        var trend = new List<ISeries>
        {
            new LineSeries<double>
            {
                Name = Strings.ChartStandingTrend,
                Values = r.Days.Select(d => Minutes(d.Standing)).ToArray(),
                Stroke = new SolidColorPaint(Semantic("StandingColor"), 3),
                Fill = null,
                GeometrySize = 8,
                GeometryStroke = new SolidColorPaint(Semantic("StandingColor"), 3),
                GeometryFill = new SolidColorPaint(Semantic("StandingColor")),
                LineSmoothness = 0,
                YToolTipLabelFormatter = p => Hm(TimeSpan.FromMinutes(p.Coordinate.PrimaryValue)),
            },
        };
        if (_goalMinutes > 0)
        {
            trend.Add(new LineSeries<double>
            {
                Name = Strings.ChartGoalLine,
                Values = r.Days.Select(_ => (double)_goalMinutes).ToArray(),
                Stroke = new SolidColorPaint(_goalColor, 2) { PathEffect = new DashEffect([8f, 6f]) },
                Fill = null,
                GeometrySize = 0,
                GeometryStroke = null,
                GeometryFill = null,
                LineSmoothness = 0,
                YToolTipLabelFormatter = p => Hm(TimeSpan.FromMinutes(p.Coordinate.PrimaryValue)),
            });
        }

        TrendSeries = [.. trend];
    }

    private static double Minutes(TimeSpan t) => Math.Round(t.TotalMinutes, 1);

    private static StackedColumnSeries<double> Column(string name, string colorKey, IEnumerable<double> values) => new()
    {
        Name = name,
        Values = values.ToArray(),
        Fill = new SolidColorPaint(Semantic(colorKey)),
        MaxBarWidth = 48,
        YToolTipLabelFormatter = p => Hm(TimeSpan.FromMinutes(p.Coordinate.PrimaryValue)),
    };

    private static PieSeries<double> Pie(string name, string colorKey, double minutes) => new()
    {
        Name = name,
        Values = [minutes],
        Fill = new SolidColorPaint(Semantic(colorKey)),
        InnerRadius = 40,
        HoverPushout = 4,
        ToolTipLabelFormatter = p => Hm(TimeSpan.FromMinutes(p.Coordinate.PrimaryValue)),
    };

    private static SKColor Semantic(string key)
    {
        var c = System.Windows.Application.Current.TryFindResource(key) is Color color ? color : Colors.Gray;
        return new SKColor(c.R, c.G, c.B, c.A);
    }

    private static Axis NewDayAxis() => new() { MinStep = 1, TextSize = 12 };

    private static Axis NewMinutesAxis() => new() { MinLimit = 0, Name = Strings.ChartMinutesAxis, TextSize = 12, NameTextSize = 12 };

    /// <summary>
    /// Recrea los pinceles de ejes y de la línea del objetivo con los colores del tema vigente (Skia no hereda los
    /// recursos WPF). Lo llama la página al cargar y en cada cambio de tema.
    /// </summary>
    public void ApplyTheme(Color text, Color secondaryText)
    {
        _textColor = new SKColor(text.R, text.G, text.B, text.A);
        _goalColor = new SKColor(secondaryText.R, secondaryText.G, secondaryText.B, secondaryText.A);
        _gridColor = _textColor.WithAlpha(40);
        ApplyAxisPaints();
        if (_result is not null) BuildCharts(_result);
    }

    private void ApplyAxisPaints()
    {
        foreach (var axis in StackedXAxes.Concat(TrendXAxes).Concat(StackedYAxes).Concat(TrendYAxes))
        {
            axis.LabelsPaint = new SolidColorPaint(_textColor);
            axis.NamePaint = new SolidColorPaint(_textColor);
        }

        foreach (var axis in StackedYAxes.Concat(TrendYAxes))
        {
            axis.SeparatorsPaint = new SolidColorPaint(_gridColor) { StrokeThickness = 1 };
        }

        foreach (var axis in StackedXAxes.Concat(TrendXAxes)) axis.SeparatorsPaint = null;
    }

    // ---- Exportar ----

    private bool CanExport() => _result is not null;

    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportCsvAsync()
    {
        if (_result is not { } r) return;
        var path = _dialogs.PickCsvSavePath($"standflow-{r.From:yyyyMMdd}-{r.To:yyyyMMdd}.csv");
        if (path is null) return;

        try
        {
            var zone = _clock.LocalZone;
            // Textos en el idioma de la app; separador y decimales de la región de Windows (así Excel separa bien).
            var formatCulture = _language.OsFormatCulture;
            var count = await Background.RunAsync(async () =>
            {
                var segments = await _history.GetAsync(r.From, r.To);
                // Se escribe en un temporal y se mueve al final: un fallo no deja un CSV a medias ni pisa uno previo.
                var temp = path + ".tmp";
                try
                {
                    await using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        await CsvExporter.WriteAsync(stream, segments, zone, formatCulture);
                    }

                    File.Move(temp, path, overwrite: true);
                }
                catch
                {
                    try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                    throw;
                }

                return segments.Count;
            });
            _snackbar.Show(
                Strings.ExportDoneTitle,
                Strings.Format(Strings.ExportSuccessFormat, count, path),
                ControlAppearance.Success,
                new SymbolIcon(SymbolRegular.CheckmarkCircle24),
                TimeSpan.FromSeconds(6));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al exportar el CSV.");
            _snackbar.Show(
                Strings.ExportErrorTitle,
                Strings.ExportFailed,
                ControlAppearance.Danger,
                new SymbolIcon(SymbolRegular.ErrorCircle24),
                TimeSpan.FromSeconds(8));
        }
    }

    // ---- Utilidades ----

    private DateOnly Today() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(_clock.UtcNow, _clock.LocalZone).DateTime);

    /// <summary>
    /// Día y mes compactos para el eje del gráfico: el patrón de fecha corta de la cultura sin el año (dd/MM, M/d,
    /// dd.MM...). <see cref="DateTimeFormatInfo.MonthDayPattern"/> queda como respaldo: es más largo ("d MMMM").
    /// </summary>
    internal static string ShortDayMonthPattern(CultureInfo culture)
    {
        var info = culture.DateTimeFormat;
        var pattern = System.Text.RegularExpressions.Regex.Replace(
            info.ShortDatePattern, @"^y+[^dM]*|[^dM]*y+[^dM]*$|y+[^dM]*", "");
        return pattern.Contains('d') && pattern.Contains('M') ? pattern : info.MonthDayPattern;
    }

    /// <summary>Fecha corta de la cultura de formatos activa.</summary>
    private static string FormatDate(DateOnly d) => d.ToString("d", CultureInfo.CurrentCulture);

    /// <summary>"h:mm".</summary>
    private static string Hm(TimeSpan t)
    {
        var minutes = (long)Math.Floor(Math.Max(0, t.TotalMinutes));
        return Strings.Format(Strings.DurationShortFormat, minutes / 60, minutes % 60);
    }
}
