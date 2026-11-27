namespace StandFlow.Application.Abstractions;

/// <summary>
/// Refresca la zona horaria local que expone el reloj (tras un cambio de hora o de zona del sistema).
/// La implementa el mismo singleton que <c>IClock</c>.
/// </summary>
public interface ITimeZoneRefresher
{
    void Refresh();
}
