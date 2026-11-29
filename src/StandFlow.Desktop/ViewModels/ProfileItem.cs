using StandFlow.Application.Profiles;
using StandFlow.Desktop.Resources;
using StandFlow.Domain.Entities;

namespace StandFlow.Desktop.ViewModels;

/// <summary>Tarjeta de un perfil en la lista de Rutinas (inmutable: se reconstruye al recargar).</summary>
public sealed class ProfileItem(RoutineProfile profile, bool isActive)
{
    public Guid Id { get; } = profile.Id;
    /// <summary>Nombre real guardado (es el que se edita).</summary>
    public string Name { get; } = profile.Name;

    /// <summary>Nombre para mostrar (traducido en los perfiles predefinidos).</summary>
    public string DisplayName { get; } = ProfileNames.Display(profile);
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

    public string CardAutomationName => Strings.Format(Strings.ProfileCardFormat, DisplayName, SittingMinutes, StandingMinutes, MovementText);

    /// <summary>Texto que UI Automation expone para el contenedor del elemento.</summary>
    public override string ToString() => CardAutomationName;

    public string UseAutomationName => Strings.Format(Strings.UseFormat, DisplayName);
    public string EditAutomationName => Strings.Format(Strings.EditFormat, DisplayName);
    public string DuplicateAutomationName => Strings.Format(Strings.DuplicateFormat, DisplayName);
    public string DeleteAutomationName => Strings.Format(Strings.DeleteFormat, DisplayName);
}
