namespace StandFlow.Application.Abstractions;

/// <summary>Inicio automático con Windows.</summary>
public interface IAutoStartService
{
    bool IsEnabled();
    void SetEnabled(bool enabled);
}
