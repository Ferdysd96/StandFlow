namespace StandFlow.Domain.Statistics;

/// <param name="Type">null = pausa.</param>
public sealed record TimelineBlock(double StartFraction, double WidthFraction, ActivityType? Type);

/// <summary>
/// Construye los bloques de la línea temporal sobre una ventana explícita. La ventana del día
/// (min(WorkStart, primer segmento) .. max(WorkEnd, ahora)) la calcula quien llama.
/// </summary>
public static class TimelineBuilder
{
    public static IReadOnlyList<TimelineBlock> Build(IReadOnlyList<SegmentRecord> segs,
        DateTimeOffset windowStartUtc, DateTimeOffset windowEndUtc)
    {
        var total = (windowEndUtc - windowStartUtc).TotalSeconds;
        if (total <= 0) return [];

        var raw = new List<(DateTimeOffset Start, DateTimeOffset End, ActivityType? Type)>();
        foreach (var s in segs)
        {
            if (s.EndUtc <= s.StartUtc) continue;
            foreach (var a in ActiveIntervals.Of(s)) raw.Add((a.Start, a.End, s.Type));
            foreach (var p in ActiveIntervals.ClippedPauses(s)) raw.Add((p.Start, p.End, null));
        }

        var blocks = new List<TimelineBlock>();
        foreach (var b in raw.OrderBy(x => x.Start))
        {
            var start = b.Start < windowStartUtc ? windowStartUtc : b.Start;
            var end = b.End > windowEndUtc ? windowEndUtc : b.End;
            if (end <= start) continue;
            blocks.Add(new TimelineBlock((start - windowStartUtc).TotalSeconds / total,
                (end - start).TotalSeconds / total, b.Type));
        }
        return blocks;
    }
}
