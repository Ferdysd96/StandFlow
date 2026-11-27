using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

using StandFlow.Desktop.Views;
using StandFlow.Domain;

namespace StandFlow.Desktop.Services;

/// <summary>
/// Tema de la aplicación. <see cref="AppTheme.System"/> sigue al de Windows con <see cref="SystemThemeWatcher"/>;
/// Claro/Oscuro lo fijan. Siempre sin Mica/Acrylic (fondo sólido).
/// </summary>
public sealed class ThemeService(MainWindow window)
{
    private bool _watching;

    /// <summary>Debe llamarse en el hilo de UI.</summary>
    public void Apply(AppTheme theme)
    {
        if (theme == AppTheme.System)
        {
            ApplicationThemeManager.Apply(FromSystem(ApplicationThemeManager.GetSystemTheme()), WindowBackdropType.None);
            if (!_watching)
            {
                SystemThemeWatcher.Watch(window, WindowBackdropType.None);
                _watching = true;
            }

            return;
        }

        if (_watching)
        {
            SystemThemeWatcher.UnWatch(window);
            _watching = false;
        }

        ApplicationThemeManager.Apply(theme == AppTheme.Dark ? ApplicationTheme.Dark : ApplicationTheme.Light,
            WindowBackdropType.None);
    }

    private static ApplicationTheme FromSystem(SystemTheme t) => t switch
    {
        SystemTheme.Dark => ApplicationTheme.Dark,
        SystemTheme.HCBlack or SystemTheme.HCWhite or SystemTheme.HC1 or SystemTheme.HC2 => ApplicationTheme.HighContrast,
        _ => ApplicationTheme.Light,
    };
}
