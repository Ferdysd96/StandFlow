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
}
