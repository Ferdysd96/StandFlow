using StandFlow.Application.Abstractions;
using StandFlow.Application.History;
using StandFlow.Application.Sessions;
using StandFlow.Domain.Policies;
using StandFlow.Domain.Statistics;
using StandFlow.Domain.Time;

namespace StandFlow.Application.Statistics;

/// <summary>Estadísticas por período; incluye el segmento en curso tomado de <see cref="SessionService.Current"/>.</summary>
public sealed class StatisticsService(
    IActivityRepository activity, ISettingsRepository settings, SessionService session, IClock clock)
{
    public async Task<StatisticsResult> GetAsync(StatsPeriod p, DateOnly? from = null, DateOnly? to = null)
    {
        var zone = clock.LocalZone;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.UtcNow, zone).DateTime);
        var (f, t) = DateRangeResolver.Resolve(p, today, from, to);

        var fromUtc = SegmentMapping.LocalMidnightUtc(f, zone);
        var toUtc = SegmentMapping.LocalMidnightUtc(t.AddDays(1), zone);
        var rows = await activity.GetSegmentsOverlappingAsync(fromUtc, toUtc);
        // El registro del en curso en la BD puede estar desfasado (checkpoint ≤ 60 s): se sustituye por el vivo.
        var live = HistoryService.LiveRecord(session);
        var records = new List<SegmentRecord>();
        foreach (var r in rows)
        {
            if (r.EndUtc is { } end && r.Id != live?.Id) records.Add(SegmentMapping.ToRecord(r, end));
        }

        if (live is not null && live.StartUtc < toUtc && live.EndUtc > fromUtc) records.Add(live);
        records.Sort((a, b) => a.StartUtc.CompareTo(b.StartUtc));

        var goal = TimeSpan.FromMinutes((await settings.GetAsync()).DailyStandingGoalMinutes);
        return StatisticsCalculator.Compute(records, f, t, zone, goal);
    }
}
