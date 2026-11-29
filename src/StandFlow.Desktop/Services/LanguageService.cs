using System.Globalization;
using System.Windows;
using System.Windows.Markup;

using StandFlow.Application.Localization;

namespace StandFlow.Desktop.Services;

/// <summary>
/// Idioma de la aplicación: recuerda las culturas de Windows al arrancar, fija las del hilo (interfaz y formatos)
/// y el idioma por defecto de WPF. Se crea antes que cualquier texto de interfaz.
/// </summary>
public sealed class LanguageService
{
    private static bool _wpfConfigured;

    /// <summary>Idioma de la interfaz de Windows (capturado al crear el servicio).</summary>
    public CultureInfo OsUiCulture { get; } = CultureInfo.CurrentUICulture;

    /// <summary>Formatos regionales de Windows (capturados al crear el servicio).</summary>
    public CultureInfo OsFormatCulture { get; } = CultureInfo.CurrentCulture;

    /// <summary>Código del idioma aplicado en esta ejecución.</summary>
    public string ActiveCode { get; private set; } = LocalizationService.Fallback;

    /// <summary>Código efectivo para un ajuste guardado ("" = idioma de Windows).</summary>
    public string Resolve(string? setting) => LocalizationService.Resolve(setting, OsUiCulture);

    /// <summary>Fija las culturas de todos los hilos para el ajuste dado.</summary>
    public void Apply(string? setting)
    {
        var code = Resolve(setting);
        var ui = CultureInfo.GetCultureInfo(code);
        var format = LocalizationService.FormatCulture(code, OsFormatCulture);
        CultureInfo.DefaultThreadCurrentUICulture = ui;
        CultureInfo.DefaultThreadCurrentCulture = format;
        CultureInfo.CurrentUICulture = ui;
        CultureInfo.CurrentCulture = format;
        ActiveCode = code;
    }

    /// <summary>
    /// Hace que los enlaces de WPF (StringFormat, fechas) usen la cultura de formatos activa y no en-US.
    /// Una sola vez, antes de crear la primera ventana.
    /// </summary>
    public void ConfigureWpf()
    {
        if (_wpfConfigured) return;
        _wpfConfigured = true;
        FrameworkElement.LanguageProperty.OverrideMetadata(
            typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(CultureInfo.CurrentCulture.IetfLanguageTag)));
    }
}
