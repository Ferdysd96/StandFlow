namespace StandFlow.Desktop.Services;

/// <summary>
/// Ejecuta llamadas a servicios de Application fuera del hilo de UI (acceso a BD, semáforo de la sesión).
/// La continuación del llamador vuelve a su contexto (el de UI) al hacer <c>await</c>.
/// </summary>
public static class Background
{
    public static Task RunAsync(Func<Task> work) => Task.Run(work);

    public static Task<T> RunAsync<T>(Func<Task<T>> work) => Task.Run(work);
}
