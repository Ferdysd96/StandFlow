using StandFlow.Application.Resources;
using StandFlow.Domain;
using StandFlow.Domain.Entities;

namespace StandFlow.Application.Profiles;

/// <summary>
/// Nombre mostrado de un perfil. La base siembra los 4 perfiles en español: se traducen por id solo mientras
/// conserven ese nombre; si el usuario renombró uno, se respeta su nombre. Los perfiles del usuario no se tocan.
/// </summary>
public static class ProfileNames
{
    private sealed record Seeded(Guid Id, string OriginalName, Func<string> Localized);

    private static readonly Seeded[] Known =
    [
        new(BuiltInProfileIds.Beginner, "Principiante", () => Messages.ProfileNameBeginner),
        new(BuiltInProfileIds.Balanced, "Equilibrado", () => Messages.ProfileNameBalanced),
        new(BuiltInProfileIds.Moderate, "Moderado", () => Messages.ProfileNameModerate),
        new(BuiltInProfileIds.Custom, "Personalizado", () => Messages.ProfileNameCustom),
    ];

    public static string Display(RoutineProfile profile)
    {
        foreach (var known in Known)
        {
            if (known.Id == profile.Id && string.Equals(profile.Name, known.OriginalName, StringComparison.Ordinal))
                return known.Localized();
        }

        return profile.Name;
    }

    /// <summary>
    /// Nombre a guardar tras editar un perfil cuyo campo se precargó con <see cref="Display"/>: si el texto sigue
    /// siendo el nombre mostrado, se conserva el nombre guardado (nunca se persiste la traducción); si el usuario
    /// lo cambió, se usa lo que escribió.
    /// </summary>
    public static string ResolveEditedName(RoutineProfile original, string editedText) =>
        ResolveEditedName(original.Name, Display(original), editedText);

    /// <summary>Igual que la sobrecarga con perfil, a partir del nombre guardado y del mostrado.</summary>
    public static string ResolveEditedName(string savedName, string displayName, string editedText) =>
        string.Equals(editedText?.Trim(), displayName.Trim(), StringComparison.Ordinal) ? savedName : editedText ?? "";
}
