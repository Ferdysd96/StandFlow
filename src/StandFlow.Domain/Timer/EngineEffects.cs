using StandFlow.Domain.Entities;

namespace StandFlow.Domain.Timer;

/// <summary>Efecto producido por un comando del motor; la capa de aplicación lo persiste o notifica.</summary>
public abstract record EngineEffect;

public record DayStarted(WorkDay Day) : EngineEffect;

/// <summary>Segmento recién abierto (copia; el motor no la modifica después).</summary>
public record SegmentStarted(ActivitySegment Segment) : EngineEffect;

/// <summary>Segmento cerrado con Status, EndReason, EndUtc, ActualSeconds, PausedSeconds y pausas finales.</summary>
public record SegmentClosed(ActivitySegment Segment) : EngineEffect;

/// <summary>Segmento demasiado corto que se descarta (no debe quedar en el historial).</summary>
public record SegmentDiscarded(Guid SegmentId) : EngineEffect;

public record PauseClosed(Guid SegmentId, PauseInterval Pause) : EngineEffect;

public record DayEnded(Guid WorkDayId, DateTimeOffset EndUtc, EndReason Reason) : EngineEffect;

public record NotificationDue(NotificationKind Kind, Guid SegmentId, ActivityType Current, ActivityType Next) : EngineEffect;

/// <summary>Siempre el último efecto de una lista no vacía: la vista del motor cambió.</summary>
public record StateChanged : EngineEffect
{
    public static StateChanged Instance { get; } = new();
}
