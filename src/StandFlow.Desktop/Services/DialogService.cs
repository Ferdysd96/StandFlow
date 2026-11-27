using Microsoft.Win32;
using Wpf.Ui.Controls;

using StandFlow.Desktop.Resources;
using StandFlow.Desktop.ViewModels;
using StandFlow.Desktop.Views;

namespace StandFlow.Desktop.Services;

/// <summary>Diálogos (<see cref="ContentDialog"/> de WPF-UI y selector de archivo) sobre la ventana principal. Hilo de UI.</summary>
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

    /// <summary>Diálogo de edición de un registro. <c>true</c> si el usuario pulsó Guardar.</summary>
    public async Task<bool> ShowSegmentEditAsync(SegmentEditModel model)
    {
        var dialog = new ContentDialog(window.DialogHost)
        {
            Title = Strings.EditDialogTitle,
            Content = new SegmentEditDialog { DataContext = model },
            PrimaryButtonText = Strings.EditDialogSave,
            CloseButtonText = Strings.EditDialogCancel,
            DefaultButton = ContentDialogButton.Primary,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    /// <returns>Ruta elegida para el CSV, o <c>null</c> si se canceló.</returns>
    public string? PickCsvSavePath(string suggestedFileName)
    {
        var dialog = new SaveFileDialog
        {
            Title = Strings.ExportCsvTitle,
            FileName = suggestedFileName,
            DefaultExt = ".csv",
            AddExtension = true,
            Filter = Strings.ExportCsvFilter,
            OverwritePrompt = true,
        };
        return dialog.ShowDialog(window) == true ? dialog.FileName : null;
    }
}
