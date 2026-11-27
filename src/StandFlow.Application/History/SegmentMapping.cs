using StandFlow.Domain.Entities;
using StandFlow.Domain.Statistics;

namespace StandFlow.Application.History;

internal static class SegmentMapping
{
    /// <summary>Convierte un segmento cerrado guardado en el registro de cálculo.</summary>
    public static SegmentRecord ToRecord(ActivitySegment a, DateTimeOffset endUtc) => new(
        a.Id, a.Type, a.StartUtc, endUtc, a.PlannedSeconds, a.ActualSeconds, a.PausedSeconds, a.Status,
        a.EndReason, a.IsManuallyEdited,
        a.Pauses.Where(p => p.EndUtc is not null).OrderBy(p => p.StartUtc)
            .Select(p => new PauseSpan(p.StartUtc, p.EndUtc!.Value, p.Reason)).ToList());

    /// <summary>Medianoche local de la fecha, en UTC (si no existe por cambio de hora, avanza hasta una hora válida).</summary>
    public static DateTimeOffset LocalMidnightUtc(DateOnly date, TimeZoneInfo zone)
        => LocalToUtc(date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), zone);

    public static DateTimeOffset LocalToUtc(DateTime local, TimeZoneInfo zone)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        while (zone.IsInvalidTime(local)) local = local.AddHours(1);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone), TimeSpan.Zero);
    }
}
