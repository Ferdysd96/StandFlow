namespace StandFlow.Domain.Statistics;

internal static class ActiveIntervals
{
    /// <summary>Pausas recortadas al segmento, ordenadas y fusionadas.</summary>
    public static List<(DateTimeOffset Start, DateTimeOffset End)> ClippedPauses(SegmentRecord s)
    {
        var clipped = s.Pauses
            .Select(p => (Start: p.StartUtc < s.StartUtc ? s.StartUtc : p.StartUtc, End: p.EndUtc > s.EndUtc ? s.EndUtc : p.EndUtc))
            .Where(p => p.End > p.Start)
            .OrderBy(p => p.Start);

        var merged = new List<(DateTimeOffset Start, DateTimeOffset End)>();
        foreach (var p in clipped)
        {
            if (merged.Count > 0 && p.Start <= merged[^1].End)
                merged[^1] = (merged[^1].Start, p.End > merged[^1].End ? p.End : merged[^1].End);
            else
                merged.Add(p);
        }
        return merged;
    }

    /// <summary>Tramos [Start, End] del segmento sin sus pausas.</summary>
    public static List<(DateTimeOffset Start, DateTimeOffset End)> Of(SegmentRecord s)
    {
        var result = new List<(DateTimeOffset, DateTimeOffset)>();
        if (s.EndUtc <= s.StartUtc) return result;

        var cursor = s.StartUtc;
        foreach (var p in ClippedPauses(s))
        {
            if (p.Start > cursor) result.Add((cursor, p.Start));
            cursor = p.End;
        }
        if (cursor < s.EndUtc) result.Add((cursor, s.EndUtc));
        return result;
    }
}
