using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace StandFlow.Desktop.Controls;

/// <summary>
/// El contenedor de NavigationView mide la página con alto infinito (su ScrollViewer dinámico). Se ata el alto de la raíz
/// de la página al del visor para que los avisos queden fijos arriba y solo se desplace el contenido propio.
/// Llamar desde <c>Loaded</c> de la página.
/// </summary>
public static class HostFit
{
    public static void Apply(FrameworkElement page, FrameworkElement root)
    {
        DependencyObject? node = VisualTreeHelper.GetParent(page);
        while (node is not null and not ScrollViewer) node = VisualTreeHelper.GetParent(node);
        if (node is ScrollViewer host)
        {
            root.SetBinding(FrameworkElement.HeightProperty,
                new Binding(nameof(ScrollViewer.ViewportHeight)) { Source = host });
        }
    }
}
