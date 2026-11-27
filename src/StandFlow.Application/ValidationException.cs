namespace StandFlow.Application;

/// <summary>Error de validación con mensajes en español listos para mostrar al usuario.</summary>
public sealed class ValidationException(IReadOnlyList<string> errors) : Exception(string.Join("\n", errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;

    public ValidationException(string error) : this([error]) { }
}
