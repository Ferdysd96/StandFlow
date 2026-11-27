using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Documents;
using System.Windows.Media;

namespace StandFlow.Desktop.Controls;

/// <summary>
/// Anillo de progreso con texto central (§7). Se dibuja en <see cref="OnRender"/> con un <see cref="ArcSegment"/>;
/// el progreso arranca arriba y avanza en sentido horario. Sin animaciones: cada cambio de propiedad invalida el dibujo.
/// </summary>
public sealed class CircularTimer : FrameworkElement
{
    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress), typeof(double), typeof(CircularTimer),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty RingBrushProperty = DependencyProperty.Register(
        nameof(RingBrush), typeof(Brush), typeof(CircularTimer),
        new FrameworkPropertyMetadata(Brushes.SteelBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
        nameof(TrackBrush), typeof(Brush), typeof(CircularTimer),
        new FrameworkPropertyMetadata(Brushes.LightGray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(
        nameof(Thickness), typeof(double), typeof(CircularTimer),
        new FrameworkPropertyMetadata(14d, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CenterTextProperty = DependencyProperty.Register(
        nameof(CenterText), typeof(string), typeof(CircularTimer),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CaptionProperty = DependencyProperty.Register(
        nameof(Caption), typeof(string), typeof(CircularTimer),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(
        typeof(CircularTimer),
        new FrameworkPropertyMetadata(Brushes.Black,
            FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CaptionBrushProperty = DependencyProperty.Register(
        nameof(CaptionBrush), typeof(Brush), typeof(CircularTimer),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FontFamilyProperty = TextElement.FontFamilyProperty.AddOwner(
        typeof(CircularTimer),
        new FrameworkPropertyMetadata(SystemFonts.MessageFontFamily,
            FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Fracción completada (0–1); fuera de rango se recorta.</summary>
    public double Progress
    {
        get => (double)GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    public Brush RingBrush
    {
        get => (Brush)GetValue(RingBrushProperty);
        set => SetValue(RingBrushProperty, value);
    }

    public Brush TrackBrush
    {
        get => (Brush)GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    public double Thickness
    {
        get => (double)GetValue(ThicknessProperty);
        set => SetValue(ThicknessProperty, value);
    }

    public string CenterText
    {
        get => (string)GetValue(CenterTextProperty);
        set => SetValue(CenterTextProperty, value);
    }

    public string Caption
    {
        get => (string)GetValue(CaptionProperty);
        set => SetValue(CaptionProperty, value);
    }

    public Brush Foreground
    {
        get => (Brush)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public Brush CaptionBrush
    {
        get => (Brush)GetValue(CaptionBrushProperty);
        set => SetValue(CaptionBrushProperty, value);
    }

    public FontFamily FontFamily
    {
        get => (FontFamily)GetValue(FontFamilyProperty);
        set => SetValue(FontFamilyProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // Cuadrado: el menor lado disponible (o un tamaño por defecto si no hay restricción).
        var side = Math.Min(availableSize.Width, availableSize.Height);
        if (double.IsInfinity(side)) side = 200;
        return new Size(side, side);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi) => InvalidateVisual();

    protected override AutomationPeer OnCreateAutomationPeer() => new CircularTimerAutomationPeer(this);

    protected override void OnRender(DrawingContext dc)
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        var thickness = Math.Max(1, Thickness);
        if (size <= thickness) return;

        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var radius = (size - thickness) / 2;

        dc.DrawEllipse(null, new Pen(TrackBrush, thickness), center, radius, radius);

        var progress = double.IsNaN(Progress) ? 0 : Math.Clamp(Progress, 0, 1);
        var ring = new Pen(RingBrush, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (progress >= 0.9999)
        {
            dc.DrawEllipse(null, new Pen(RingBrush, thickness), center, radius, radius);
        }
        else if (progress > 0)
        {
            var angle = progress * 2 * Math.PI;
            var start = new Point(center.X, center.Y - radius);
            var end = new Point(center.X + radius * Math.Sin(angle), center.Y - radius * Math.Cos(angle));
            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open())
            {
                ctx.BeginFigure(start, false, false);
                ctx.ArcTo(end, new Size(radius, radius), 0, progress > 0.5, SweepDirection.Clockwise, true, false);
            }

            geometry.Freeze();
            dc.DrawGeometry(null, ring, geometry);
        }

        var pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var inner = size - 2 * thickness;
        var typeface = new Typeface(FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        var text = Text(CenterText, typeface, Math.Max(8, inner * 0.22), Foreground, pixelsPerDip);
        var caption = Text(Caption, new Typeface(FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            Math.Max(8, inner * 0.09), CaptionBrush, pixelsPerDip);

        var gap = caption.Text.Length > 0 ? inner * 0.02 : 0;
        var total = text.Height + gap + caption.Height;
        var top = center.Y - total / 2;
        dc.DrawText(text, new Point(center.X - text.Width / 2, top));
        dc.DrawText(caption, new Point(center.X - caption.Width / 2, top + text.Height + gap));
    }

    private static FormattedText Text(string? s, Typeface typeface, double size, Brush brush, double pixelsPerDip) =>
        new(s ?? "", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, size, brush, pixelsPerDip);
}

/// <summary>Expone el anillo en UI Automation (nombre = <c>AutomationProperties.Name</c>, p. ej. "Sentado: 12:34 restante").</summary>
internal sealed class CircularTimerAutomationPeer(CircularTimer owner) : FrameworkElementAutomationPeer(owner)
{
    protected override string GetClassNameCore() => nameof(CircularTimer);

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
}
