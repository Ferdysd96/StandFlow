using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

using StandFlow.Desktop.Views;
using StandFlow.Domain;

namespace StandFlow.Desktop.Services;

/// <summary>
/// Tema de la aplicación. <see cref="AppTheme.System"/> sigue al de Windows con <see cref="SystemThemeWatcher"/>;
/// Claro/Oscuro lo fijan. Siempre sin Mica/Acrylic (fondo sólido). El watcher se engancha a la ventana solo cuando
/// está cargada (con <c>--minimized</c> puede no cargarse nunca): mientras tanto se difiere a <c>Loaded</c>.
/// </summary>
public sealed class ThemeService(MainWindow window)
{
    private bool _wantWatch;
    private bool _watching;
    private bool _deferred;

    /// <summary>Debe llamarse en el hilo de UI.</summary>
    public void Apply(AppTheme theme)
    {
        _wantWatch = theme == AppTheme.System;
        var applied = theme switch
        {
            AppTheme.Dark => ApplicationTheme.Dark,
            AppTheme.Light => ApplicationTheme.Light,
            _ => FromSystem(ApplicationThemeManager.GetSystemTheme()),
        };
        ApplicationThemeManager.Apply(applied, WindowBackdropType.None);
        SyncWatcher();
    }

    private void SyncWatcher()
    {
        if (!window.IsLoaded)
        {
            if (!_deferred)
            {
                _deferred = true;
                window.Loaded += OnWindowLoaded;
            }

            return;
        }

        if (_wantWatch && !_watching)
        {
            SystemThemeWatcher.Watch(window, WindowBackdropType.None);
            _watching = true;
        }
        else if (!_wantWatch && _watching)
        {
            SystemThemeWatcher.UnWatch(window);
            _watching = false;
        }
    }

    private void OnWindowLoaded(object sender, System.Windows.RoutedEventArgs e)
    {
        window.Loaded -= OnWindowLoaded;
        _deferred = false;
        // El tema del sistema pudo cambiar mientras la ventana no existía.
        if (_wantWatch) ApplicationThemeManager.Apply(FromSystem(ApplicationThemeManager.GetSystemTheme()), WindowBackdropType.None);
        SyncWatcher();
    }

    private static ApplicationTheme FromSystem(SystemTheme t) => t switch
    {
        SystemTheme.Dark => ApplicationTheme.Dark,
        SystemTheme.HCBlack or SystemTheme.HCWhite or SystemTheme.HC1 or SystemTheme.HC2 => ApplicationTheme.HighContrast,
        _ => ApplicationTheme.Light,
    };
}
