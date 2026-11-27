using Microsoft.Win32;
using StandFlow.Application.Abstractions;

namespace StandFlow.Infrastructure.Platform;

public sealed class RegistryAutoStartService(string runKeyPath, string exePath) : IAutoStartService
{
    private const string ValueName = "StandFlow";

    public bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(runKeyPath);
        return key?.GetValue(ValueName) is string;
    }

    public void SetEnabled(bool enabled)
    {
        if (enabled)
        {
            using var key = Registry.CurrentUser.CreateSubKey(runKeyPath);
            key.SetValue(ValueName, $"\"{exePath}\" --minimized", RegistryValueKind.String);
        }
        else
        {
            using var key = Registry.CurrentUser.OpenSubKey(runKeyPath, writable: true);
            key?.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }
}
