using System.ComponentModel;
using System.Windows;

using Microsoft.Extensions.DependencyInjection;

using StandFlow.Application.Sessions;
using StandFlow.Desktop.Hosting;
using StandFlow.Desktop.Tray;
using StandFlow.Desktop.Views.Pages;

namespace StandFlow.Desktop.Views;

public partial class MainWindow
{
    private readonly IServiceProvider _services;
    private readonly SessionService _session;
    private readonly AppLifetime _lifetime;
    private Type? _pendingPage;

    public MainWindow(IServiceProvider services, SessionService session, AppLifetime lifetime, Wpf.Ui.ISnackbarService snackbar)
    {
        _services = services;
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
        // El estado de la barra lateral usa el ViewModel de la bandeja (ya se mantiene al día con cada cambio de la
        // sesión). No puede resolverse en el constructor: depende de NavigationService, que a su vez depende de esta ventana.
        StatusCard.DataContext = _services.GetRequiredService<TrayViewModel>();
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
