using CommunityToolkit.Mvvm.ComponentModel;

namespace StandFlow.Desktop.ViewModels;

/// <summary>Base de los ViewModels de sección: título y descripción de la cabecera de la página.</summary>
public abstract class SectionViewModel(string title, string description) : ObservableObject
{
    public string Title { get; } = title;

    public string Description { get; } = description;
}
