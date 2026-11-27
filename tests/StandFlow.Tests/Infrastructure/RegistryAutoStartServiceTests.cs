using Microsoft.Win32;
using StandFlow.Infrastructure.Platform;

namespace StandFlow.Tests.Infrastructure;

public sealed class RegistryAutoStartServiceTests : IDisposable
{
    private const string KeyPath = @"Software\StandFlowTests\Run";

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(@"Software\StandFlowTests", throwOnMissingSubKey: false);

    [Fact]
    public void autostart_roundtrip()
    {
        var svc = new RegistryAutoStartService(KeyPath, @"C:\Apps\StandFlow\StandFlow.exe");
        Assert.False(svc.IsEnabled());
        svc.SetEnabled(true);
        Assert.True(svc.IsEnabled());
        using (var key = Registry.CurrentUser.OpenSubKey(KeyPath))
            Assert.Equal(@"""C:\Apps\StandFlow\StandFlow.exe"" --minimized", key!.GetValue("StandFlow"));
        svc.SetEnabled(false);
        Assert.False(svc.IsEnabled());
    }

    [Fact]
    public void disable_when_absent_does_not_throw()
        => new RegistryAutoStartService(KeyPath, "x.exe").SetEnabled(false);
}
