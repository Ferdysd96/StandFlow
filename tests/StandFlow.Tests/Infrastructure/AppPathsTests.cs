using StandFlow.Infrastructure;

namespace StandFlow.Tests.Infrastructure;

public class AppPathsTests
{
    [Fact]
    public void AppPaths_default()
    {
        var p = AppPaths.Resolve(@"C:\x", @"C:\L");
        Assert.Equal(Path.Combine(@"C:\L", "StandFlow"), p.DataDirectory);
        Assert.Equal(Path.Combine(@"C:\L", "StandFlow", "standflow.db"), p.DatabasePath);
        Assert.Equal(Path.Combine(@"C:\L", "StandFlow", "logs"), p.LogsDirectory);
        Assert.False(p.IsPortable);
    }

    [Fact]
    public void AppPaths_portable()
    {
        var tmp = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(tmp.FullName, "portable.txt"), "");
            var p = AppPaths.Resolve(tmp.FullName, @"C:\L");
            Assert.Equal(Path.Combine(tmp.FullName, "data"), p.DataDirectory);
            Assert.True(p.IsPortable);
        }
        finally { tmp.Delete(true); }
    }
}
