using StandFlow.Domain.Statistics;
using StandFlow.Domain.Timer;

namespace StandFlow.Application.Sessions;

/// <summary>Estado inmutable de la sesión para la UI, recalculado tras cada comando y checkpoint.</summary>
/// <param name="TodaySitting">Tiempo activo de hoy (fecha local), incluido el segmento en curso.</param>
/// <param name="TodaySegments">Segmentos que tocan el día local de hoy; el en curso con fin = ahora.</param>
/// <param name="EndPromptActive">Se mostró "¿Finalizar jornada?" y el usuario no eligió seguir trabajando.</param>
/// <param name="LastRecovery">Resultado de la recuperación al iniciar (null si no había nada que restaurar).</param>
/// <param name="ComputedAtTimestamp">
/// Marca monotónica (<see cref="Domain.Time.IClock.MonotonicTimestamp"/>) del instante en que se calcularon
/// <see cref="Engine"/> y los totales: la UI extrapola desde aquí (<see cref="LiveExtrapolator"/>).
/// </param>
/// <param name="Sequence">Número de publicación, creciente: permite descartar una vista más vieja que la ya vista.</param>
/// <param name="MovementGoal">Objetivo diario de movimiento de la configuración vigente (cero = sin objetivo).</param>
public sealed record SessionSnapshotView(
    EngineView Engine,
    TimeSpan TodaySitting,
    TimeSpan TodayStanding,
    TimeSpan TodayMovement,
    TimeSpan StandingGoal,
    IReadOnlyList<SegmentRecord> TodaySegments,
    bool EndPromptActive,
    RecoveryOutcome? LastRecovery,
    long ComputedAtTimestamp = 0,
    long Sequence = 0,
    TimeSpan MovementGoal = default)
{
    public static SessionSnapshotView Empty { get; } = new(
        EngineView.Idle, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, [], false, null);
}
