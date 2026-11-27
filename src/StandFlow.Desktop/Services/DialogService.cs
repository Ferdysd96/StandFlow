using Wpf.Ui.Controls;

using StandFlow.Desktop.Views;

namespace StandFlow.Desktop.Services;

/// <summary>Diálogos de confirmación (<see cref="ContentDialog"/> de WPF-UI) sobre la ventana principal. Hilo de UI.</summary>
public sealed class DialogService(MainWindow window)
{
    /// <returns><c>true</c> si el usuario pulsó el botón primario.</returns>
    public async Task<bool> ConfirmAsync(string title, string message, string primaryText, string closeText)
    {
        var dialog = new ContentDialog(window.DialogHost)
        {
            Title = title,
            Content = new System.Windows.Controls.TextBlock
            {
                Text = message,
                TextWrapping = System.Windows.TextWrapping.Wrap,
            },
            PrimaryButtonText = primaryText,
            CloseButtonText = closeText,
            DefaultButton = ContentDialogButton.Close,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }
}
