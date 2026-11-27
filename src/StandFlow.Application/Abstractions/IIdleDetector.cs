namespace StandFlow.Application.Abstractions;

/// <summary>Detecta la última interacción del usuario con teclado o ratón.</summary>
public interface IIdleDetector
{
    DateTimeOffset GetLastInputUtc();
}
