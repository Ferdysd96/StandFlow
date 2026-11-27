namespace StandFlow.Domain.Timer;

public enum RecoveryOutcome { NothingToRestore, Resumed, ClosedAfterCrash, ClosedDayAfterExit }

/// <summary>Decisión de recuperación al iniciar la app.</summary>
/// <param name="GapStartUtc">Con <see cref="RecoveryOutcome.Resumed"/>: inicio del tramo fuera de la app.</param>
/// <param name="CloseAtUtc">Con un cierre: instante en que se cierran segmento y jornada.</param>
public sealed record RecoveryPlan(RecoveryOutcome Outcome, DateTimeOffset? GapStartUtc, DateTimeOffset? CloseAtUtc);

/// <summary>Reglas de §6 "Salir y volver" y "Recuperación ante cierre inesperado".</summary>
public static class RecoveryPlanner
{
    /// <summary>Tras un cierre inesperado solo se retoma si el último checkpoint es más reciente que esto.</summary>
    public static readonly TimeSpan CrashResumeWindow = TimeSpan.FromMinutes(15);

    /// <param name="exitedAtUtc">Instante de la salida voluntaria; si falta se usa el último checkpoint.</param>
    public static RecoveryPlan Plan(EngineSnapshot snap, bool exitedCleanly, DateTimeOffset lastCheckpointUtc,
        DateTimeOffset? exitedAtUtc, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        if (snap.State == TimerState.Idle || snap.Day is null || snap.Segment is null)
            return new RecoveryPlan(RecoveryOutcome.NothingToRestore, null, null);

        var sameDate = LocalDate(nowUtc, zone) == snap.Day.LocalDate;

        if (exitedCleanly)
        {
            var exitAt = exitedAtUtc ?? lastCheckpointUtc;
            return sameDate
                ? new RecoveryPlan(RecoveryOutcome.Resumed, exitAt, null)
                : new RecoveryPlan(RecoveryOutcome.ClosedDayAfterExit, null, exitAt);
        }

        // Un reloj que retrocedió deja un hueco negativo: cuenta como reciente.
        return sameDate && nowUtc - lastCheckpointUtc < CrashResumeWindow
            ? new RecoveryPlan(RecoveryOutcome.Resumed, lastCheckpointUtc, null)
            : new RecoveryPlan(RecoveryOutcome.ClosedAfterCrash, null, lastCheckpointUtc);
    }

    public static DateOnly LocalDate(DateTimeOffset utc, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, zone).DateTime);
}
