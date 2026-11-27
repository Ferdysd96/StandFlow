using System.Windows;

using StandFlow.Desktop.ViewModels;

namespace StandFlow.Desktop.Views.Pages;

public partial class RoutinesPage
{
    public RoutinesPage(RoutinesViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    public RoutinesViewModel ViewModel { get; }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Controls.HostFit.Apply(this, Root);
        await ViewModel.AttachAsync();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => ViewModel.Detach();
}
