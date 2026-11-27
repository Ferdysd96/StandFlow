using System.Windows;

using StandFlow.Desktop.Controls;
using StandFlow.Desktop.ViewModels;

namespace StandFlow.Desktop.Views.Pages;

public partial class HistoryPage
{
    public HistoryPage(HistoryViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    public HistoryViewModel ViewModel { get; }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        HostFit.Apply(this, Root);
        await ViewModel.AttachAsync();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => ViewModel.Detach();
}
