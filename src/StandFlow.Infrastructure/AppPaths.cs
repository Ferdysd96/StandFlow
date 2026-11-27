namespace StandFlow.Infrastructure;

public sealed record AppPaths(string DataDirectory, string DatabasePath, string LogsDirectory, bool IsPortable)
{
    public static AppPaths Resolve(string exeDirectory, string localAppData)
    {
        var portable = File.Exists(Path.Combine(exeDirectory, "portable.txt"));
        var dir = portable
            ? Path.Combine(exeDirectory, "data")
            : Path.Combine(localAppData, "StandFlow");
        return new AppPaths(dir, Path.Combine(dir, "standflow.db"), Path.Combine(dir, "logs"), portable);
    }
}
