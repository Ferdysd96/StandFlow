namespace StandFlow.Domain.Timer;

public static class SegmentClosing
{
    public static readonly TimeSpan DiscardThreshold = TimeSpan.FromSeconds(30);

    /// <summary>Estado final de un segmento al cerrarse; <c>null</c> = descartar.</summary>
    public static SegmentStatus? Resolve(EndReason reason, TimeSpan active, TimeSpan planned)
    {
        if (reason == EndReason.RecoveredAfterCrash) return SegmentStatus.Interrupted;
        if (active >= planned) return SegmentStatus.Completed;
        if (reason == EndReason.Skip) return SegmentStatus.Skipped;
        if (reason is EndReason.ManualSwitch or EndReason.Reset && active < DiscardThreshold) return null;
        return SegmentStatus.EndedEarly;
    }
}
