using System.Windows.Media;

using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

using StandFlow.Desktop.Views;
using StandFlow.Domain;

namespace StandFlow.Desktop.Services;

/// <summary>
/// Tema de la aplicación. <see cref="AppTheme.System"/> sigue al de Windows con <see cref="SystemThemeWatcher"/>;
/// Claro/Oscuro lo fijan. Siempre sin Mica/Acrylic (fondo sólido). El watcher se engancha a la ventana solo cuando
/// está cargada (con <c>--minimized</c> puede no cargarse nunca): mientras tanto se difiere a <c>Loaded</c>.
/// Además de los colores de WPF-UI, cambia la paleta propia (<c>Palette.Dark/Light.xaml</c>) y fija el acento verde.
/// </summary>
public sealed class ThemeService(MainWindow window)
{
    private static readonly Color Accent = Color.FromRgb(0x22, 0xC5, 0x5E);

    private bool _wantWatch;
    private bool _watching;
    private bool _deferred;
    private bool _hooked;

    /// <summary>Debe llamarse en el hilo de UI.</summary>
    public void Apply(AppTheme theme)
    {
        Hook();
        _wantWatch = theme == AppTheme.System;
        var applied = theme switch
        {
            AppTheme.Dark => ApplicationTheme.Dark,
            AppTheme.Light => ApplicationTheme.Light,
            _ => FromSystem(ApplicationThemeManager.GetSystemTheme()),
        };
        ApplicationThemeManager.Apply(applied, WindowBackdropType.None);
        ApplyPalette(applied);
        SyncWatcher();
    }

    /// <summary>
    /// El cambio de tema puede venir también del <see cref="SystemThemeWatcher"/> (que llama a WPF-UI directamente):
    /// por eso la paleta propia se sincroniza con el evento de WPF-UI y no solo desde <see cref="Apply"/>.
    /// </summary>
    private void Hook()
    {
        if (_hooked) return;
        _hooked = true;
        ApplicationThemeManager.Changed += (theme, _) => ApplyPalette(theme);
    }

    private void ApplyPalette(ApplicationTheme theme)
    {
        var uri = new Uri(
            theme == ApplicationTheme.Light ? "Resources/Palette.Light.xaml" : "Resources/Palette.Dark.xaml",
            UriKind.Relative);
        foreach (var dictionary in System.Windows.Application.Current.Resources.MergedDictionaries)
        {
            if (dictionary.Source?.OriginalString.Contains("Palette.", StringComparison.Ordinal) != true) continue;
            if (dictionary.Source.OriginalString != uri.OriginalString) dictionary.Source = uri;
            break;
        }

        // WPF-UI recalcula el acento con el del sistema en cada cambio de tema: se vuelve a fijar el verde de la app.
        ApplicationAccentColorManager.Apply(Accent, theme == ApplicationTheme.Light ? ApplicationTheme.Light : ApplicationTheme.Dark);

        // WPF-UI pinta la ventana con su fondo sólido en cada cambio de tema: se recupera el degradado de la paleta,
        // diferido para ir después de la actualización de WPF-UI (que puede ocurrir tras este evento).
        window.Dispatcher.BeginInvoke(() => window.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "SfWindowBrush"), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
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
