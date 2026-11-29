using StandFlow.Application.Abstractions;
using Windows.ApplicationModel;

namespace StandFlow.Infrastructure.Platform;

/// <summary>
/// Inicio automático para la app empaquetada (MSIX / Microsoft Store). Usa la tarea de inicio declarada en el
/// manifiesto (<c>StandFlowStartup</c>): Windows ignora la clave Run en apps empaquetadas.
/// </summary>
public sealed class StartupTaskAutoStartService : IAutoStartService
{
    public const string TaskId = "StandFlowStartup";

    public bool IsEnabled()
    {
        var task = StartupTask.GetAsync(TaskId).AsTask().GetAwaiter().GetResult();
        return task.State is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
    }

    public void SetEnabled(bool enabled)
    {
        var task = StartupTask.GetAsync(TaskId).AsTask().GetAwaiter().GetResult();
        if (enabled)
        {
            // Si el usuario lo desactivó desde Configuración de Windows, Windows no lo vuelve a activar solo: se queda
            // desactivado y IsEnabled devuelve false.
            task.RequestEnableAsync().AsTask().GetAwaiter().GetResult();
        }
        else
        {
            task.Disable();
        }
    }
}

/// <summary>Detecta si el proceso corre con identidad de paquete (MSIX).</summary>
public static class PackageIdentity
{
    private const int NoPackageHResult = unchecked((int)0x80073D54); // APPMODEL_ERROR_NO_PACKAGE

    public static bool IsPackaged()
    {
        try
        {
            _ = Package.Current;
            return true;
        }
        // WinRT puede envolver el error como InvalidOperationException (no COMException) según el build:
        // comparar el HResult cubre ambos casos.
        catch (Exception ex) when (ex.HResult == NoPackageHResult)
        {
            return false;
        }
    }
}
