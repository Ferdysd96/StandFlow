using StandFlow.Application.Abstractions;
using StandFlow.Application.Sessions;
using StandFlow.Domain;
using StandFlow.Domain.Entities;
using StandFlow.Domain.Statistics;
using StandFlow.Domain.Time;

namespace StandFlow.Application.History;

public sealed record SegmentEdit(Guid Id, ActivityType Type, DateTime StartLocal, DateTime EndLocal, SegmentStatus Status);

public enum EditError { None, NotFound, InProgress, EndBeforeStart, Overlaps, EndInFuture }

/// <summary>Consulta, edición y borrado de segmentos del historial.</summary>
public sealed class HistoryService(IActivityRepository activity, SessionService session, IClock clock)
{
    public event EventHandler? Changed;

    /// <summary>
    /// Segmentos que intersectan [from 00:00 local, to+1 00:00 local), ordenados por inicio. El segmento en curso se
    /// devuelve con los datos vivos de <see cref="SessionService.Current"/> (fin = ahora, estado InProgress; la UI no
    /// permite editarlo). Un registro en curso huérfano en la BD (sin sesión que lo respalde) se omite.
    /// </summary>
    public async Task<IReadOnlyList<SegmentRecord>> GetAsync(DateOnly from, DateOnly to)
    {
        var zone = clock.LocalZone;
        var fromUtc = SegmentMapping.LocalMidnightUtc(from, zone);
        var toUtc = SegmentMapping.LocalMidnightUtc(to.AddDays(1), zone);
        var rows = await activity.GetSegmentsOverlappingAsync(fromUtc, toUtc);
        var live = LiveRecord(session);
        var list = new List<SegmentRecord>();
        foreach (var r in rows)
        {
            // El repositorio trata el en curso como abierto: se acota al rango con su fin real (ahora).
            if (live is not null && r.Id == live.Id)
            {
                if (live.StartUtc < toUtc && live.EndUtc > fromUtc) list.Add(live);
            }
            else if (r.EndUtc is { } end) list.Add(SegmentMapping.ToRecord(r, end));
        }

        list.Sort((a, b) => a.StartUtc.CompareTo(b.StartUtc));
        return list;
    }

    public async Task<EditError> EditAsync(SegmentEdit e)
    {
        if (e.Status is SegmentStatus.InProgress) return EditError.InProgress;

        var seg = await activity.GetSegmentAsync(e.Id);
        if (seg is null) return EditError.NotFound;
        var live = LiveRecord(session);
        if (seg.Status == SegmentStatus.InProgress || seg.EndUtc is null || live?.Id == seg.Id)
            return EditError.InProgress;

        var zone = clock.LocalZone;
        var start = ResolveInstant(e.StartLocal, seg.StartUtc, zone);
        var end = ResolveInstant(e.EndLocal, seg.EndUtc.Value, zone);
        if (end <= start) return EditError.EndBeforeStart;
        // Un registro cerrado no puede terminar después de ahora: sería tiempo que aún no ocurrió.
        if (end > clock.UtcNow) return EditError.EndInFuture;

        if (await activity.OverlapsAsync(start, end, seg.Id)) return EditError.Overlaps;
        // OverlapsAsync ignora los segmentos sin fin: se comprueba aparte contra el que está en curso.
        if (live is not null && start < live.EndUtc && end > live.StartUtc) return EditError.Overlaps;

        var kept = new List<PauseInterval>();
        foreach (var p in seg.Pauses)
        {
            if (p.EndUtc is not { } pEnd) continue;
            var s = p.StartUtc > start ? p.StartUtc : start;
            var f = pEnd < end ? pEnd : end;
            if (f <= s) continue;
            p.StartUtc = s;
            p.EndUtc = f;
            kept.Add(p);
        }

        var paused = kept.Aggregate(TimeSpan.Zero, (sum, p) => sum + (p.EndUtc!.Value - p.StartUtc));
        seg.Type = e.Type;
        seg.StartUtc = start;
        seg.EndUtc = end;
        seg.Status = e.Status;
        seg.Pauses = kept;
        seg.PausedSeconds = (int)paused.TotalSeconds;
        seg.ActualSeconds = (int)((end - start - paused).TotalSeconds);
        seg.IsManuallyEdited = true;

        await activity.UpsertSegmentAsync(seg);
        await AfterChangeAsync();
        return EditError.None;
    }

    public async Task<EditError> DeleteAsync(Guid id)
    {
        var seg = await activity.GetSegmentAsync(id);
        if (seg is null) return EditError.NotFound;
        if (seg.Status == SegmentStatus.InProgress || seg.EndUtc is null || session.Current.Engine.SegmentId == id)
            return EditError.InProgress;

        await activity.DeleteSegmentAsync(id);
        await AfterChangeAsync();
        return EditError.None;
    }

    /// <summary>Registro del segmento en curso según la sesión (puede tener hasta un checkpoint de antigüedad).</summary>
    internal static SegmentRecord? LiveRecord(SessionService session)
    {
        var current = session.Current;
        if (current.Engine.SegmentId is not { } id) return null;
        return current.TodaySegments.FirstOrDefault(r => r.Id == id && r.Status == SegmentStatus.InProgress);
    }

    /// <summary>
    /// El diálogo trabaja a precisión de segundos y sin offset: si la hora pedida coincide (al segundo) con la local del
    /// instante guardado, se conserva ese instante exacto (sub-segundos y la ocurrencia correcta de una hora ambigua).
    /// </summary>
    internal static DateTimeOffset ResolveInstant(DateTime requestedLocal, DateTimeOffset stored, TimeZoneInfo zone)
    {
        var storedLocal = TimeZoneInfo.ConvertTime(stored, zone).DateTime;
        return TruncateToSecond(storedLocal) == TruncateToSecond(requestedLocal)
            ? stored
            : SegmentMapping.LocalToUtc(requestedLocal, zone);
    }

    private static DateTime TruncateToSecond(DateTime d) => new(d.Ticks - d.Ticks % TimeSpan.TicksPerSecond);

    private async Task AfterChangeAsync()
    {
        // Sin sesión inicializada (InvalidOperationException) no hay totales de hoy que refrescar.
        try { await session.RefreshTodayAsync(); }
        catch (InvalidOperationException) { }

        Changed?.Invoke(this, EventArgs.Empty);
    }
}
