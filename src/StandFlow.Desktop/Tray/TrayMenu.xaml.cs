namespace StandFlow.Desktop.Tray;

/// <summary>Menú contextual de la bandeja; su DataContext es <see cref="TrayViewModel"/>.</summary>
public partial class TrayMenu
{
    public TrayMenu(TrayViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();

        // El estado mostrado se refrescaba solo con cada cambio de la sesión y cada 30 s: puede estar viejo (p. ej. el
        // restante). Al abrir el menú se toma la vista actual de la sesión para que lo que se ve sea lo vigente.
        Opened += (_, _) => viewModel.Refresh();
    }
}
