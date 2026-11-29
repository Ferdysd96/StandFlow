namespace StandFlow.Desktop.Hosting;

/// <summary>
/// Argumentos de línea de comandos: <c>--cleanup</c> (desinstalador), <c>--minimized</c> (inicio con Windows) y
/// <c>--restarted</c> (reinicio pedido desde Configuración: espera a que termine la instancia anterior).
/// </summary>
public sealed record StartupOptions(bool Cleanup, bool Minimized, bool Restarted)
{
    public static StartupOptions Parse(IEnumerable<string> args)
    {
        var set = new HashSet<string>(args, StringComparer.OrdinalIgnoreCase);
        return new StartupOptions(set.Contains("--cleanup"), set.Contains("--minimized"), set.Contains("--restarted"));
    }
}
