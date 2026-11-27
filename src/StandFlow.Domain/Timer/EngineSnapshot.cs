namespace StandFlow.Domain.Timer;

/// <summary>
/// Estado interno completo del motor, serializable con System.Text.Json. Solo guarda duraciones e
/// instantes de pared: las marcas monotónicas valen dentro de un proceso y <see cref="TimerEngine.Restore"/>
/// las reconstruye con el reloj nuevo.
/// </summary>
/// <param name="Day">Jornada abierta, o null en Idle.</param>
/// <param name="Segment">Segmento en curso, o null en Idle.</param>
public sealed record EngineSnapshot(TimerState State, WorkDaySnapshot? Day, SegmentSnapshot? Segment)
{
    public static EngineSnapshot Idle { get; } = new(TimerState.Idle, null, null);
}

public sealed record WorkDaySnapshot(Guid Id, DateOnly LocalDate, DateTimeOffset StartedUtc, string ProfileSnapshot);

/// <param name="Active">Tiempo activo al tomar la instantánea.</param>
/// <param name="Pauses">Pausas cerradas del segmento (su suma es el tiempo pausado).</param>
/// <param name="SnoozedUntilUtc">Instante de pared en que vence el posponer, si hay uno.</param>
public sealed record SegmentSnapshot(
    Guid Id,
    ActivityType Type,
    DateTimeOffset StartUtc,
    TimeSpan Planned,
    TimeSpan Active,
    IReadOnlyList<PauseSnapshot> Pauses,
    OpenPauseSnapshot? OpenPause,
    bool EarlyNotified,
    bool DueNotified,
    DateTimeOffset? SnoozedUntilUtc);

public sealed record PauseSnapshot(Guid Id, PauseReason Reason, DateTimeOffset StartUtc, DateTimeOffset EndUtc);

/// <param name="DerivedStartUtc">Inicio en la línea de tiempo derivada del segmento.</param>
/// <param name="WallStartUtc">Referencia de pared con la que se mide la duración.</param>
/// <param name="ResumeTo">Estado previo a la pausa, al que vuelve el motor al reanudar.</param>
public sealed record OpenPauseSnapshot(
    Guid Id, PauseReason Reason, DateTimeOffset DerivedStartUtc, DateTimeOffset WallStartUtc, TimerState ResumeTo);
