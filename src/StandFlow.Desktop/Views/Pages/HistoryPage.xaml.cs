using System.Windows;

using StandFlow.Desktop.Controls;
using StandFlow.Desktop.ViewModels;

namespace StandFlow.Desktop.Views.Pages;

public partial class HistoryPage
{
    private Window? _window;

    public HistoryPage(HistoryViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        IsVisibleChanged += (_, _) => ViewModel.SetVisible(IsShown());
    }

    public HistoryViewModel ViewModel { get; }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        HostFit.Apply(this, Root);
        _window = Window.GetWindow(this);
        if (_window is not null) _window.StateChanged += OnWindowStateChanged;
        await ViewModel.AttachAsync(IsShown());
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_window is not null) _window.StateChanged -= OnWindowStateChanged;
        _window = null;
        ViewModel.Detach();
    }

    /// <summary>Visible de verdad: página visible (ventana no oculta en la bandeja) y ventana no minimizada.</summary>
    private bool IsShown() => IsVisible && _window?.WindowState != WindowState.Minimized;

    private void OnWindowStateChanged(object? sender, EventArgs e) => ViewModel.SetVisible(IsShown());
}
