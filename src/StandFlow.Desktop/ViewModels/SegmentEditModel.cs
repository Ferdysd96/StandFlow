using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;

using StandFlow.Application.History;
using StandFlow.Desktop.Resources;
using StandFlow.Domain;
using StandFlow.Domain.Statistics;

namespace StandFlow.Desktop.ViewModels;

/// <summary>Estado del diálogo de edición de un registro (fechas y horas locales).</summary>
public sealed partial class SegmentEditModel : ObservableObject
{
    private static readonly string[] TimeFormats = ["hh\\:mm\\:ss", "h\\:mm\\:ss", "hh\\:mm", "h\\:mm"];

    public SegmentEditModel(SegmentRecord record, TimeZoneInfo zone, DateTimeOffset nowUtc)
    {
        Id = record.Id;
        LatestDate = TimeZoneInfo.ConvertTime(nowUtc, zone).Date;
        var start = TimeZoneInfo.ConvertTime(record.StartUtc, zone).DateTime;
        var end = TimeZoneInfo.ConvertTime(record.EndUtc, zone).DateTime;
        _selectedType = Types.First(o => o.Value == record.Type);
        _selectedStatus = Statuses.FirstOrDefault(o => o.Value == record.Status) ?? Statuses[0];
        _startDate = start.Date;
        _startTime = start.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        _endDate = end.Date;
        _endTime = end.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        (_origStart, _origEnd, _origStartText, _origEndText) = (start, end, _startTime, _endTime);
    }

    private readonly DateTime _origStart;
    private readonly DateTime _origEnd;
    private readonly string _origStartText;
    private readonly string _origEndText;

    public Guid Id { get; }

    /// <summary>Hoy (fecha local): el selector de fechas no ofrece días futuros; la hora la valida el servicio.</summary>
    public DateTime LatestDate { get; }

    public IReadOnlyList<Option<ActivityType>> Types { get; } =
    [
        new(ActivityType.Sitting, Strings.ActivitySitting),
        new(ActivityType.Standing, Strings.ActivityStanding),
        new(ActivityType.Movement, Strings.ActivityMovement),
    ];

    public IReadOnlyList<Option<SegmentStatus>> Statuses { get; } =
    [
        new(SegmentStatus.Completed, Strings.StatusCompleted),
        new(SegmentStatus.EndedEarly, Strings.StatusEndedEarly),
        new(SegmentStatus.Skipped, Strings.StatusSkipped),
        new(SegmentStatus.Interrupted, Strings.StatusInterrupted),
    ];

    [ObservableProperty] private Option<ActivityType> _selectedType;
    [ObservableProperty] private Option<SegmentStatus> _selectedStatus;
    [ObservableProperty] private DateTime? _startDate;
    [ObservableProperty] private string _startTime;
    [ObservableProperty] private DateTime? _endDate;
    [ObservableProperty] private string _endTime;
    [ObservableProperty] private string _errorMessage = "";

    public bool HasError => ErrorMessage.Length > 0;

    partial void OnErrorMessageChanged(string value) => OnPropertyChanged(nameof(HasError));

    /// <summary>Construye la edición; <c>null</c> si las fechas u horas no son válidas.</summary>
    public SegmentEdit? TryBuild()
    {
        if (StartDate is not { } sd || EndDate is not { } ed
            || !TryTime(StartTime, out var st) || !TryTime(EndTime, out var et))
        {
            return null;
        }

        // Campo sin tocar: se envía la hora original con toda su precisión (el texto solo llega a segundos).
        var startLocal = sd.Date == _origStart.Date && StartTime == _origStartText ? _origStart : sd.Date + st;
        var endLocal = ed.Date == _origEnd.Date && EndTime == _origEndText ? _origEnd : ed.Date + et;
        return new SegmentEdit(Id, SelectedType.Value, startLocal, endLocal, SelectedStatus.Value);
    }

    private static bool TryTime(string text, out TimeSpan time) =>
        TimeSpan.TryParseExact(text.Trim(), TimeFormats, CultureInfo.InvariantCulture, out time)
        && time >= TimeSpan.Zero && time < TimeSpan.FromDays(1);

    public static string Describe(EditError error) => error switch
    {
        EditError.NotFound => Strings.EditErrorNotFound,
        EditError.InProgress => Strings.EditErrorInProgress,
        EditError.EndBeforeStart => Strings.EditErrorEndBeforeStart,
        EditError.Overlaps => Strings.EditErrorOverlaps,
        EditError.EndInFuture => Strings.EditErrorEndInFuture,
        _ => "",
    };
}
