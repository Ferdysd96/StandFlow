using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using Drawing = System.Drawing;

namespace StandFlow.Desktop.Tray;

/// <summary>Icono de bandeja dibujado en código: círculo del color de la actividad con una silueta simple.</summary>
public static class TrayIconFactory
{
    private const int Size = 32;

    /// <summary>Genera la imagen del icono (congelada). Debe llamarse en un hilo STA (el de UI).</summary>
    public static ImageSource Create(Color fill)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var background = new SolidColorBrush(fill);
            background.Freeze();
            dc.DrawEllipse(background, null, new Point(Size / 2.0, Size / 2.0), Size / 2.0, Size / 2.0);

            // Silueta: cabeza y torso redondeado, en blanco.
            dc.DrawEllipse(Brushes.White, null, new Point(16, 9.5), 4, 4);
            dc.DrawRoundedRectangle(Brushes.White, null, new Rect(10.5, 15, 11, 12), 4.5, 4.5);
        }

        var bitmap = new RenderTargetBitmap(Size, Size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>
    /// Convierte la imagen en un <see cref="Drawing.Icon"/> propio (el llamador lo libera). H.NotifyIcon solo
    /// convierte imágenes con URI, así que el icono se asigna con <c>TaskbarIcon.Icon</c>.
    /// </summary>
    public static Drawing.Icon ToIcon(ImageSource image)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create((BitmapSource)image));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        stream.Position = 0;

        using var bitmap = new Drawing.Bitmap(stream);
        var handle = bitmap.GetHicon();
        try
        {
            using var borrowed = Drawing.Icon.FromHandle(handle);
            return (Drawing.Icon)borrowed.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
