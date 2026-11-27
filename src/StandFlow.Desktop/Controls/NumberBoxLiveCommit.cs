using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

using Wpf.Ui.Controls;

namespace StandFlow.Desktop.Controls;

/// <summary>
/// <c>NumberBox</c> solo confirma su valor al perder el foco o con Enter. Este comportamiento adjunto, puesto en la
/// raíz de una página, adelanta el valor (entero dentro de rango) mientras se escribe para que el formulario
/// se marque como modificado y las estimaciones se recalculen en vivo.
/// </summary>
public static class NumberBoxLiveCommit
{
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
        "Enabled", typeof(bool), typeof(NumberBoxLiveCommit), new PropertyMetadata(false, OnEnabledChanged));

    public static bool GetEnabled(DependencyObject d) => (bool)d.GetValue(EnabledProperty);

    public static void SetEnabled(DependencyObject d, bool value) => d.SetValue(EnabledProperty, value);

    private static void OnEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element) return;
        var handler = new TextChangedEventHandler(OnTextChanged);
        element.RemoveHandler(TextBoxBase.TextChangedEvent, handler);
        if ((bool)e.NewValue) element.AddHandler(TextBoxBase.TextChangedEvent, handler);
    }

    private static void OnTextChanged(object sender, TextChangedEventArgs e)
    {
        if (e.OriginalSource is not NumberBox box) return;
        if (!double.TryParse(box.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var value)) return;
        if (value < box.Minimum || value > box.Maximum || box.Value == value) return;
        box.Value = value;
    }
}
