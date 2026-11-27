using System.Text.Json;

using StandFlow.Domain.Timer;

namespace StandFlow.Application.Sessions;

/// <summary>
/// Contenido de <c>TimerSnapshot.EngineJson</c>: la instantánea del motor más el estado propio de la sesión
/// que debe sobrevivir a un reinicio (fecha del aviso de objetivo y decisiones de fin de jornada).
/// </summary>
internal sealed record PersistedSession(
    EngineSnapshot Engine,
    DateOnly? GoalNotifiedDate,
    bool KeepWorkingChosen,
    bool EndPromptShown)
{
    public string ToJson() => JsonSerializer.Serialize(this, EngineSnapshot.JsonOptions);

    public static PersistedSession FromJson(string json)
    {
        var s = JsonSerializer.Deserialize<PersistedSession>(json, EngineSnapshot.JsonOptions);
        return s?.Engine is null ? throw new JsonException("Instantánea de sesión vacía.") : s;
    }
}
