#pragma warning disable CA2255 // Las pruebas son un ejecutable: el inicializador de módulo es intencional.
using System.Globalization;
using System.Runtime.CompilerServices;

namespace StandFlow.Tests;

/// <summary>
/// Las pruebas existentes comparan textos en español (es-CL): se fija esa cultura por defecto para todos los hilos.
/// Las pruebas de otros idiomas usan <see cref="Use"/>.
/// </summary>
internal static class TestCulture
{
    [ModuleInitializer]
    internal static void Init()
    {
        var ui = CultureInfo.GetCultureInfo("es");
        var format = CultureInfo.GetCultureInfo("es-CL");
        CultureInfo.DefaultThreadCurrentUICulture = ui;
        CultureInfo.DefaultThreadCurrentCulture = format;
        CultureInfo.CurrentUICulture = ui;
        CultureInfo.CurrentCulture = format;
    }

    /// <summary>Cambia la cultura del contexto actual hasta liberar el resultado (usar con <c>using var _ = ...</c>).</summary>
    public static IDisposable Use(string ui, string format)
    {
        var restore = new Restore(CultureInfo.CurrentUICulture, CultureInfo.CurrentCulture);
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(ui);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(format);
        return restore;
    }

    private sealed class Restore(CultureInfo ui, CultureInfo format) : IDisposable
    {
        public void Dispose()
        {
            CultureInfo.CurrentUICulture = ui;
            CultureInfo.CurrentCulture = format;
        }
    }
}
