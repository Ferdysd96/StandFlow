using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;
using Wpf.Ui.Appearance;

using StandFlow.Desktop.ViewModels;

namespace StandFlow.Desktop.Views.Pages;

/// <summary>
/// Dashboard. El ViewModel es singleton: la página lo adjunta en <c>Loaded</c> y lo suelta en <c>Unloaded</c>, e informa
/// su visibilidad (que también refleja la de la ventana) para que el reloj de 1 s solo corra cuando se ve.
/// </summary>
public partial class DashboardPage
{
    public DashboardPage(DashboardViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        IsVisibleChanged += OnIsVisibleChanged;
    }

    public DashboardViewModel ViewModel { get; }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        FitToHost();
        ViewModel.Attach(this, IsVisible);
        ApplicationThemeManager.Changed += OnThemeChanged;
        ApplyChartTheme();
        // Foco dentro de la página para que funcionen los atajos (Espacio, Ctrl+→) sin activar ningún botón.
        if (!IsKeyboardFocusWithin) Root.Focus();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ApplicationThemeManager.Changed -= OnThemeChanged;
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

    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) =>
        ViewModel.SetVisible(this, (bool)e.NewValue);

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
