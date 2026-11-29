using System.Diagnostics;

namespace StandFlow.Desktop.Services;

/// <summary>
/// Enlaces públicos del proyecto. Solo se abren en el navegador del sistema: la app no hace llamadas de red
/// ni envía datos.
/// </summary>
public static class ProjectLinks
{
    /// <summary>Página de patrocinio de GitHub Sponsors.</summary>
    public const string Sponsor = "https://github.com/sponsors/Ferdysd96";

    /// <summary>Abre la URL en el navegador predeterminado.</summary>
    public static void Open(string url) =>
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
}
