namespace StandFlow.Desktop.Tray;

/// <summary>Menú contextual de la bandeja; su DataContext es <see cref="TrayViewModel"/>.</summary>
public partial class TrayMenu
{
    public TrayMenu(TrayViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
    }
}
