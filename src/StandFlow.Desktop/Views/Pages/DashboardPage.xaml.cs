using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

using CommunityToolkit.Mvvm.Input;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;
using Wpf.Ui.Appearance;

using StandFlow.Desktop.ViewModels;

namespace StandFlow.Desktop.Views.Pages;

/// <summary>
/// Dashboard. El ViewModel es singleton: la página lo adjunta en <c>Loaded</c> y lo suelta en <c>Unloaded</c>, e informa
/// si se ve (página visible y ventana no minimizada) para que el reloj de 1 s solo corra entonces.
/// Atajos en <c>PreviewKeyDown</c> (antes que el botón enfocado): Espacio pausa o reanuda, Ctrl+→ salta.
/// </summary>
public partial class DashboardPage
{
    private Window? _window;

    public DashboardPage(DashboardViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        IsVisibleChanged += OnIsVisibleChanged;
        PreviewKeyDown += OnPreviewKeyDown;
        IsKeyboardFocusWithinChanged += OnKeyboardFocusWithinChanged;
    }

    public DashboardViewModel ViewModel { get; }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        FitToHost();
        _window = Window.GetWindow(this);
        if (_window is not null) _window.StateChanged += OnWindowStateChanged;
        ViewModel.Attach(this, IsShown());
        ApplicationThemeManager.Changed += OnThemeChanged;
        ApplyChartTheme();
        // Solo si nada de la ventana tiene el foco: no se le quita a la navegación.
        if (NothingFocused()) Root.Focus();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ApplicationThemeManager.Changed -= OnThemeChanged;
        if (_window is not null) _window.StateChanged -= OnWindowStateChanged;
        _window = null;
        ViewModel.Detach(this);
    }

    /// <summary>
    /// El contenedor de NavigationView mide la página con alto infinito (su ScrollViewer dinámico). Se ata el alto de la
    /// página al de ese visor para que los avisos queden fijos arriba y solo se desplace el contenido propio.
    /// </summary>
    private void FitToHost()
    {
        DependencyObject? node = VisualTreeHelper.GetParent(this);
        while (node is not null and not ScrollViewer) node = VisualTreeHelper.GetParent(node);
        if (node is ScrollViewer host)
        {
            Root.SetBinding(HeightProperty, new Binding(nameof(ScrollViewer.ViewportHeight)) { Source = host });
        }
    }

    private bool IsShown() => IsVisible && _window?.WindowState != WindowState.Minimized;

    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) =>
        ViewModel.SetVisible(this, IsShown());

    private void OnWindowStateChanged(object? sender, EventArgs e) => ViewModel.SetVisible(this, IsShown());

    private async void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Handled || IsTextInput(e.OriginalSource as DependencyObject)) return;

        IAsyncRelayCommand? command = (e.Key, Keyboard.Modifiers) switch
        {
            (Key.Space, ModifierKeys.None) => ViewModel.TogglePauseCommand,
            (Key.Right, ModifierKeys.Control) => ViewModel.SkipCommand,
            _ => null,
        };
        if (command is null) return;

        // Se consume siempre: el botón enfocado no debe activarse además del atajo.
        e.Handled = true;
        if (e.IsRepeat || !command.CanExecute(null)) return;
        await command.ExecuteAsync(null);
        RestoreFocus();
    }

    /// <summary>Campos donde Espacio o Ctrl+→ editan texto o abren la lista: ahí no hay atajo.</summary>
    private bool IsTextInput(DependencyObject? source)
    {
        for (var node = source; node is not null && !ReferenceEquals(node, this); node = ParentOf(node))
        {
            if (node is TextBoxBase or PasswordBox or ComboBox) return true;
        }

        return false;
    }

    private static DependencyObject? ParentOf(DependencyObject node) =>
        node is Visual or System.Windows.Media.Media3D.Visual3D
            ? VisualTreeHelper.GetParent(node)
            : LogicalTreeHelper.GetParent(node);

    /// <summary>
    /// Si el elemento enfocado desaparece (p. ej. "Pausar" se oculta al pausar), el foco queda en la ventana y los atajos
    /// de la página dejan de llegar: se devuelve a la página, salvo que el foco esté en otro control de la ventana.
    /// </summary>
    private void OnKeyboardFocusWithinChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!(bool)e.NewValue) Dispatcher.BeginInvoke(DispatcherPriority.Input, RestoreFocus);
    }

    private void RestoreFocus()
    {
        if (IsLoaded && IsVisible && !IsKeyboardFocusWithin && _window?.IsActive == true && NothingFocused())
        {
            Root.Focus();
        }
    }

    private bool NothingFocused() =>
        Keyboard.FocusedElement is not DependencyObject focused || ReferenceEquals(focused, _window ?? Window.GetWindow(this));

    private void OnThemeChanged(ApplicationTheme theme, Color accent) => ApplyChartTheme();

    /// <summary>LiveCharts dibuja con Skia: los colores de texto del tema se le pasan explícitamente.</summary>
    private void ApplyChartTheme()
    {
        var text = ColorOf("TextFillColorPrimaryBrush", Colors.Black);
        var background = ColorOf("SolidBackgroundFillColorQuarternaryBrush", Colors.White);
        DistributionChart.LegendTextPaint = new SolidColorPaint(ToSk(text));
        DistributionChart.TooltipTextPaint = new SolidColorPaint(ToSk(text));
        DistributionChart.TooltipBackgroundPaint = new SolidColorPaint(ToSk(background));
    }

    private Color ColorOf(string key, Color fallback) =>
        TryFindResource(key) is SolidColorBrush b ? b.Color : fallback;

    private static SKColor ToSk(Color c) => new(c.R, c.G, c.B, c.A);
}
