using StandFlow.Application.Profiles;
using StandFlow.Desktop.Resources;
using StandFlow.Domain.Entities;

namespace StandFlow.Desktop.ViewModels;

/// <summary>Tarjeta de un perfil en la lista de Rutinas (inmutable: se reconstruye al recargar).</summary>
public sealed class ProfileItem(RoutineProfile profile, bool isActive)
{
    public Guid Id { get; } = profile.Id;
    public string Name { get; } = ProfileNames.Display(profile);
    public int SittingMinutes { get; } = profile.SittingMinutes;
    public int StandingMinutes { get; } = profile.StandingMinutes;
    public int MovementMinutes { get; } = profile.MovementMinutes;
    public bool MovementEnabled { get; } = profile.MovementEnabled;
    public bool IsBuiltIn { get; } = profile.IsBuiltIn;
    public bool IsActive { get; } = isActive;

    public bool CanUse => !IsActive;
    public bool CanEdit => !IsBuiltIn;
    public bool CanDelete => !IsBuiltIn;

    public string SittingText => Strings.Format(Strings.MinutesFormat, SittingMinutes);
    public string StandingText => Strings.Format(Strings.MinutesFormat, StandingMinutes);
    public string MovementText => MovementEnabled ? Strings.Format(Strings.MinutesFormat, MovementMinutes) : Strings.MovementOff;

    public string CardAutomationName => Strings.Format(Strings.ProfileCardFormat, Name, SittingMinutes, StandingMinutes, MovementText);

    /// <summary>Texto que UI Automation expone para el contenedor del elemento.</summary>
    public override string ToString() => CardAutomationName;

    public string UseAutomationName => Strings.Format(Strings.UseFormat, Name);
    public string EditAutomationName => Strings.Format(Strings.EditFormat, Name);
    public string DuplicateAutomationName => Strings.Format(Strings.DuplicateFormat, Name);
    public string DeleteAutomationName => Strings.Format(Strings.DeleteFormat, Name);
}
