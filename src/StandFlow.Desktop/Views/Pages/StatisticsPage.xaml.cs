using StandFlow.Desktop.ViewModels;

namespace StandFlow.Desktop.Views.Pages;

public partial class StatisticsPage
{
    public StatisticsPage(StatisticsViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
    }

    public StatisticsViewModel ViewModel { get; }
}
