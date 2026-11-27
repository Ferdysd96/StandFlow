using System.Windows;
using System.Windows.Media;

using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;
using Wpf.Ui.Appearance;

using StandFlow.Desktop.Controls;
using StandFlow.Desktop.ViewModels;

namespace StandFlow.Desktop.Views.Pages;

public partial class StatisticsPage
{
    private Window? _window;

    public StatisticsPage(StatisticsViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        IsVisibleChanged += (_, _) => ViewModel.SetVisible(IsShown());
    }

    public StatisticsViewModel ViewModel { get; }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        HostFit.Apply(this, Root);
        ApplicationThemeManager.Changed += OnThemeChanged;
        ApplyChartTheme();
        _window = Window.GetWindow(this);
        if (_window is not null) _window.StateChanged += OnWindowStateChanged;
        await ViewModel.AttachAsync(IsShown());
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ApplicationThemeManager.Changed -= OnThemeChanged;
        if (_window is not null) _window.StateChanged -= OnWindowStateChanged;
        _window = null;
        ViewModel.Detach();
    }

    private bool IsShown() => IsVisible && _window?.WindowState != WindowState.Minimized;

    private void OnWindowStateChanged(object? sender, EventArgs e) => ViewModel.SetVisible(IsShown());

    private void OnThemeChanged(ApplicationTheme theme, Color accent) => ApplyChartTheme();

    /// <summary>LiveCharts dibuja con Skia: los colores de texto del tema se le pasan explícitamente y se recrean al cambiarlo.</summary>
    private void ApplyChartTheme()
    {
        var text = ColorOf("TextFillColorPrimaryBrush", Colors.Black);
        var secondary = ColorOf("TextFillColorSecondaryBrush", Colors.Gray);
        var background = ColorOf("SolidBackgroundFillColorQuarternaryBrush", Colors.White);
        foreach (var chart in new LiveChartsCore.SkiaSharpView.WPF.CartesianChart[] { StackedChart, TrendChart })
        {
            chart.LegendTextPaint = new SolidColorPaint(ToSk(text));
            chart.TooltipTextPaint = new SolidColorPaint(ToSk(text));
            chart.TooltipBackgroundPaint = new SolidColorPaint(ToSk(background));
        }

        DistributionChart.LegendTextPaint = new SolidColorPaint(ToSk(text));
        DistributionChart.TooltipTextPaint = new SolidColorPaint(ToSk(text));
        DistributionChart.TooltipBackgroundPaint = new SolidColorPaint(ToSk(background));
        ViewModel.ApplyTheme(text, secondary);
    }

    private Color ColorOf(string key, Color fallback) =>
        TryFindResource(key) is SolidColorBrush b ? b.Color : fallback;

    private static SKColor ToSk(Color c) => new(c.R, c.G, c.B, c.A);
}
