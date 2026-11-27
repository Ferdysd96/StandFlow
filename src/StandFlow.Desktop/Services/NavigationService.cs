using System.Windows;

using StandFlow.Desktop.Views;

namespace StandFlow.Desktop.Services;

/// <summary>Muestra la ventana principal y navega entre secciones. Debe usarse en el hilo de UI.</summary>
public sealed class NavigationService(MainWindow window)
{
    public void Navigate(Type pageType)
    {
        ShowWindow();
        window.NavigateTo(pageType);
    }

    public void ShowWindow()
    {
        if (!window.IsVisible) window.Show();
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Activate();
    }
}
