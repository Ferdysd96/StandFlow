using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

using StandFlow.Desktop.ViewModels;
using Wpf.Ui.Controls;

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
        // NumberBox solo confirma su valor al perder el foco o con Enter; aquí se adelanta mientras se escribe
        // para que la estimación se recalcule en vivo.
        AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler(OnNumberTextChanged));
    }

    public RoutinesViewModel ViewModel { get; }

    private async void OnLoaded(object sender, RoutedEventArgs e) => await ViewModel.AttachAsync();

    private void OnUnloaded(object sender, RoutedEventArgs e) => ViewModel.Detach();

    private static void OnNumberTextChanged(object sender, TextChangedEventArgs e)
    {
        if (e.OriginalSource is not NumberBox box) return;
        if (!double.TryParse(box.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var value)) return;
        if (value < box.Minimum || value > box.Maximum || box.Value == value) return;
        box.Value = value;
    }
}
