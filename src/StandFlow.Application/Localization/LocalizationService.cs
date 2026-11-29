using System.Globalization;

namespace StandFlow.Application.Localization;

/// <summary>Idiomas soportados y resolución del idioma efectivo: ajuste del usuario, idioma de Windows o inglés.</summary>
public static class LocalizationService
{
    /// <summary>Valor del ajuste para "idioma de Windows".</summary>
    public const string Automatic = "";

    /// <summary>Idioma cuando el de Windows no está soportado.</summary>
    public const string Fallback = "en";

    public static IReadOnlyList<string> SupportedCodes { get; } = ["en", "de", "es", "fr", "pt-BR"];

    /// <summary>Un código soportado (sin distinguir mayúsculas) o <see cref="Automatic"/> si el valor no es válido.</summary>
    public static string Normalize(string? setting)
    {
        var value = (setting ?? "").Trim();
        return SupportedCodes.FirstOrDefault(c => string.Equals(c, value, StringComparison.OrdinalIgnoreCase))
            ?? Automatic;
    }

    /// <summary>Código de idioma efectivo para el ajuste guardado y el idioma de la interfaz de Windows.</summary>
    public static string Resolve(string? setting, CultureInfo osUiCulture)
    {
        var normalized = Normalize(setting);
        if (normalized.Length > 0) return normalized;

        return osUiCulture.TwoLetterISOLanguageName switch
        {
            "en" => "en",
            "de" => "de",
            "es" => "es",
            "fr" => "fr",
            "pt" => "pt-BR",
            _ => Fallback,
        };
    }

    /// <summary>
    /// Cultura de formatos (fechas, números, separador de listas): la región de Windows si su idioma coincide con
    /// el de la aplicación; si no, la cultura por defecto del idioma.
    /// </summary>
    public static CultureInfo FormatCulture(string code, CultureInfo osFormatCulture)
    {
        var language = code == "pt-BR" ? "pt" : code;
        if (!osFormatCulture.IsNeutralCulture
            && string.Equals(osFormatCulture.TwoLetterISOLanguageName, language, StringComparison.OrdinalIgnoreCase))
            return osFormatCulture;

        return CultureInfo.GetCultureInfo(code switch
        {
            "de" => "de-DE",
            "es" => "es-ES",
            "fr" => "fr-FR",
            "pt-BR" => "pt-BR",
            _ => "en-US",
        });
    }
}
