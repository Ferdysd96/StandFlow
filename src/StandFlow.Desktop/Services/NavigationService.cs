using System.Windows;

using StandFlow.Desktop.Hosting;
using StandFlow.Desktop.Views;

namespace StandFlow.Desktop.Services;

/// <summary>Muestra la ventana principal y navega entre secciones. Debe usarse en el hilo de UI.</summary>
public sealed class NavigationService(MainWindow window, AppLifetime lifetime)
{
    public void Navigate(Type pageType)
    {
        if (lifetime.IsExiting) return;
        ShowWindow();
        window.NavigateTo(pageType);
    }

    /// <summary>No hace nada mientras la app sale: la ventana ya se ocultó y no debe reaparecer.</summary>
    public void ShowWindow()
    {
        if (lifetime.IsExiting) return;
        if (!window.IsVisible) window.Show();
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Activate();
    }
}
