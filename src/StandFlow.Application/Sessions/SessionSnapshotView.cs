using StandFlow.Domain.Statistics;
using StandFlow.Domain.Timer;

namespace StandFlow.Application.Sessions;

/// <summary>Estado inmutable de la sesión para la UI, recalculado tras cada comando y checkpoint.</summary>
/// <param name="TodaySitting">Tiempo activo de hoy (fecha local), incluido el segmento en curso.</param>
/// <param name="TodaySegments">Segmentos que tocan el día local de hoy; el en curso con fin = ahora.</param>
/// <param name="EndPromptActive">Se mostró "¿Finalizar jornada?" y el usuario no eligió seguir trabajando.</param>
/// <param name="LastRecovery">Resultado de la recuperación al iniciar (null si no había nada que restaurar).</param>
public sealed record SessionSnapshotView(
    EngineView Engine,
    TimeSpan TodaySitting,
    TimeSpan TodayStanding,
    TimeSpan TodayMovement,
    TimeSpan StandingGoal,
    IReadOnlyList<SegmentRecord> TodaySegments,
    bool EndPromptActive,
    RecoveryOutcome? LastRecovery)
{
    public static SessionSnapshotView Empty { get; } = new(
        EngineView.Idle, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, [], false, null);
}
