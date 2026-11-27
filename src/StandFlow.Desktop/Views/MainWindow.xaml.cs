using System.ComponentModel;
using System.Windows;

using StandFlow.Application.Sessions;
using StandFlow.Desktop.Hosting;
using StandFlow.Desktop.Views.Pages;

namespace StandFlow.Desktop.Views;

public partial class MainWindow
{
    private readonly SessionService _session;
    private readonly AppLifetime _lifetime;
    private Type? _pendingPage;

    public MainWindow(IServiceProvider services, SessionService session, AppLifetime lifetime, Wpf.Ui.ISnackbarService snackbar)
    {
        _session = session;
        _lifetime = lifetime;
        InitializeComponent();
        RootNavigation.SetServiceProvider(services);
        snackbar.SetSnackbarPresenter(RootSnackbar);
        Loaded += OnLoaded;
    }

    /// <summary>Anfitrión de los <c>ContentDialog</c> de WPF-UI (cubre toda la ventana).</summary>
    public Wpf.Ui.Controls.ContentDialogHost DialogHost => RootContentDialog;

    /// <summary>Navega a la sección; si la ventana aún no cargó, lo hace al cargar.</summary>
    public void NavigateTo(Type pageType)
    {
        if (IsLoaded) RootNavigation.Navigate(pageType);
        else _pendingPage = pageType;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        RootNavigation.Navigate(_pendingPage ?? typeof(DashboardPage));
        _pendingPage = null;
    }

    /// <summary>Cerrar = ocultar a la bandeja si MinimizeToTrayOnClose; si no, equivale a "Salir".</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_lifetime.IsExiting)
        {
            e.Cancel = true;
            if (_session.Settings.MinimizeToTrayOnClose) Hide();
            else _ = _lifetime.RequestExitAsync();
        }

        base.OnClosing(e);
    }
}
