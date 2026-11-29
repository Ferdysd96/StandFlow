using StandFlow.Application.Profiles;
using StandFlow.Domain;
using StandFlow.Domain.Entities;

namespace StandFlow.Tests.Application;

public class ProfileNamesTests
{
    private static RoutineProfile P(Guid id, string name) => new() { Id = id, Name = name };

    [Fact]
    public void Seeded_profile_shows_its_name_in_the_ui_language()
    {
        Assert.Equal("Principiante", ProfileNames.Display(P(BuiltInProfileIds.Beginner, "Principiante")));
        Assert.Equal("Equilibrado", ProfileNames.Display(P(BuiltInProfileIds.Balanced, "Equilibrado")));
        Assert.Equal("Moderado", ProfileNames.Display(P(BuiltInProfileIds.Moderate, "Moderado")));
        Assert.Equal("Personalizado", ProfileNames.Display(P(BuiltInProfileIds.Custom, "Personalizado")));
    }

    [Fact]
    public void Renamed_seeded_profile_keeps_the_name_the_user_chose() =>
        Assert.Equal("Mi rutina", ProfileNames.Display(P(BuiltInProfileIds.Custom, "Mi rutina")));

    [Fact]
    public void User_profile_with_a_seeded_name_is_not_translated() =>
        Assert.Equal("Moderado", ProfileNames.Display(P(Guid.NewGuid(), "Moderado")));
}
