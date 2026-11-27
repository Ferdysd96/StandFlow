using StandFlow.Desktop.ViewModels;

namespace StandFlow.Desktop.Views.Pages;

public partial class RoutinesPage
{
    public RoutinesPage(RoutinesViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
    }

    public RoutinesViewModel ViewModel { get; }
}
