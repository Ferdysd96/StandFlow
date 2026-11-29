using StandFlow.Domain.Entities;

namespace StandFlow.Application.Profiles;

/// <summary>Nombre mostrado de los perfiles (la Task 3 traduce los sembrados).</summary>
public static class ProfileNames
{
    public static string Display(RoutineProfile profile) => profile.Name;
}
