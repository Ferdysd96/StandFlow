namespace StandFlow.Application.Abstractions;

/// <summary>Timer único de la sesión: ejecuta <paramref name="callback"/> una vez tras <paramref name="due"/>.</summary>
public interface ITimerScheduler
{
    /// <returns>Al desecharlo se cancela la ejecución pendiente.</returns>
    IDisposable Schedule(TimeSpan due, Func<Task> callback);
}
