using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

using StandFlow.Desktop.Resources;
using StandFlow.Domain;
using StandFlow.Domain.Statistics;

namespace StandFlow.Desktop.Controls;

/// <summary>
/// Barra horizontal de la jornada (§7): un bloque por tramo activo con el color de su actividad y huecos de pausa en
/// gris, sobre una pista del color del tema. Las fracciones vienen de <see cref="TimelineBuilder"/>; las horas locales
/// de la ventana (<see cref="WindowStart"/>–<see cref="WindowEnd"/>) solo se usan para el tooltip de cada bloque.
/// </summary>
public sealed class DayTimeline : FrameworkElement
{
    private const double BarHeight = 24;
    private const double Radius = 4;

    public static readonly DependencyProperty BlocksProperty = DependencyProperty.Register(
        nameof(Blocks), typeof(IReadOnlyList<TimelineBlock>), typeof(DayTimeline),
        new FrameworkPropertyMetadata(Array.Empty<TimelineBlock>(), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty WindowStartProperty = DependencyProperty.Register(
        nameof(WindowStart), typeof(DateTime), typeof(DayTimeline), new PropertyMetadata(default(DateTime)));

    public static readonly DependencyProperty WindowEndProperty = DependencyProperty.Register(
        nameof(WindowEnd), typeof(DateTime), typeof(DayTimeline), new PropertyMetadata(default(DateTime)));

    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
        nameof(TrackBrush), typeof(Brush), typeof(DayTimeline),
        new FrameworkPropertyMetadata(Brushes.LightGray, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly ToolTip _tip = new();

    public DayTimeline()
    {
        // Un único ToolTip cuyo contenido sigue al bloque bajo el cursor; sin bloque no se abre.
        ToolTipService.SetInitialShowDelay(this, 200);
        ToolTip = _tip;
        ToolTipOpening += OnToolTipOpening;
    }

    public IReadOnlyList<TimelineBlock> Blocks
    {
        get => (IReadOnlyList<TimelineBlock>)GetValue(BlocksProperty);
        set => SetValue(BlocksProperty, value);
    }

    /// <summary>Hora local de inicio de la ventana (fracción 0).</summary>
    public DateTime WindowStart
    {
        get => (DateTime)GetValue(WindowStartProperty);
        set => SetValue(WindowStartProperty, value);
    }

    /// <summary>Hora local de fin de la ventana (fracción 1).</summary>
    public DateTime WindowEnd
    {
        get => (DateTime)GetValue(WindowEndProperty);
        set => SetValue(WindowEndProperty, value);
    }

    public Brush TrackBrush
    {
        get => (Brush)GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width, BarHeight);

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi) => InvalidateVisual();

    protected override AutomationPeer OnCreateAutomationPeer() => new DayTimelineAutomationPeer(this);

    protected override void OnRender(DrawingContext dc)
    {
        var width = ActualWidth;
        if (width <= 0) return;

        var height = Math.Min(BarHeight, ActualHeight > 0 ? ActualHeight : BarHeight);
        var bar = new Rect(0, (ActualHeight - height) / 2, width, height);
        dc.DrawRoundedRectangle(TrackBrush, null, bar, Radius, Radius);

        var blocks = Blocks;
        if (blocks is null || blocks.Count == 0) return;

        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        dc.PushClip(new RectangleGeometry(bar, Radius, Radius));
        foreach (var b in blocks)
        {
            var x0 = Snap(b.StartFraction * width, scale);
            var x1 = Snap((b.StartFraction + b.WidthFraction) * width, scale);
            // Un tramo muy corto sigue siendo visible (al menos un píxel físico).
            if (x1 - x0 < 1 / scale) x1 = x0 + 1 / scale;
            dc.DrawRectangle(BrushFor(b.Type), null, new Rect(x0, bar.Top, x1 - x0, bar.Height));
        }

        dc.Pop();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var text = TextAt(e.GetPosition(this).X);
        if (text is null)
        {
            _tip.IsOpen = false;
            return;
        }

        _tip.Content = text;
    }

    private void OnToolTipOpening(object sender, ToolTipEventArgs e)
    {
        var text = TextAt(Mouse.GetPosition(this).X);
        if (text is null) e.Handled = true;
        else _tip.Content = text;
    }

    private string? TextAt(double x)
    {
        var width = ActualWidth;
        var blocks = Blocks;
        if (width <= 0 || blocks is null || WindowEnd <= WindowStart) return null;

        var f = x / width;
        // El último bloque que contiene el punto (las pausas se agregan después de su tramo activo).
        TimelineBlock? hit = null;
        foreach (var b in blocks)
        {
            if (f >= b.StartFraction && f <= b.StartFraction + b.WidthFraction) hit = b;
        }

        if (hit is null) return null;

        var span = WindowEnd - WindowStart;
        var start = WindowStart + span * hit.StartFraction;
        var end = WindowStart + span * (hit.StartFraction + hit.WidthFraction);
        var name = hit.Type switch
        {
            ActivityType.Sitting => Strings.ActivitySitting,
            ActivityType.Standing => Strings.ActivityStanding,
            ActivityType.Movement => Strings.ActivityMovement,
            _ => Strings.TimelinePause,
        };
        return Strings.Format(Strings.TimelineTooltipFormat, name,
            start.ToString("HH:mm", CultureInfo.InvariantCulture), end.ToString("HH:mm", CultureInfo.InvariantCulture));
    }

    private Brush BrushFor(ActivityType? t) => (TryFindResource(t switch
    {
        ActivityType.Sitting => "SittingBrush",
        ActivityType.Standing => "StandingBrush",
        ActivityType.Movement => "MovementBrush",
        _ => "PausedBrush",
    }) as Brush) ?? Brushes.Gray;

    private static double Snap(double x, double scale) => Math.Round(x * scale) / scale;
}

/// <summary>Expone la línea temporal en UI Automation como imagen con nombre.</summary>
internal sealed class DayTimelineAutomationPeer(DayTimeline owner) : FrameworkElementAutomationPeer(owner)
{
    protected override string GetClassNameCore() => nameof(DayTimeline);

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;
}
