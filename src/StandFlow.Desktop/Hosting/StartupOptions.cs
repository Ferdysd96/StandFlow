namespace StandFlow.Desktop.Hosting;

/// <summary>Argumentos de línea de comandos: <c>--cleanup</c> (desinstalador) y <c>--minimized</c> (inicio con Windows).</summary>
public sealed record StartupOptions(bool Cleanup, bool Minimized)
{
    public static StartupOptions Parse(IEnumerable<string> args)
    {
        var set = new HashSet<string>(args, StringComparer.OrdinalIgnoreCase);
        return new StartupOptions(set.Contains("--cleanup"), set.Contains("--minimized"));
    }
}
