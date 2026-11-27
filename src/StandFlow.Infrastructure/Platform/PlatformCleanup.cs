using Microsoft.Toolkit.Uwp.Notifications;
using StandFlow.Application.Abstractions;

namespace StandFlow.Infrastructure.Platform;

/// <summary>Usado por --cleanup: quita el inicio automático y el registro del AUMID.</summary>
public static class PlatformCleanup
{
    public static void Run(IAutoStartService autoStart)
    {
        try { autoStart.SetEnabled(false); }
        catch (Exception) { /* limpieza de mejor esfuerzo */ }
        try { ToastNotificationManagerCompat.Uninstall(); }
        catch (Exception) { /* limpieza de mejor esfuerzo */ }
    }
}
