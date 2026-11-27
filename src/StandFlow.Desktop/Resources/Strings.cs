using System.Globalization;
using System.Resources;

namespace StandFlow.Desktop.Resources;

/// <summary>Acceso tipado a los textos de <c>Strings.resx</c> (recurso neutro, en español). Usable desde XAML con x:Static.</summary>
public static class Strings
{
    private static readonly ResourceManager Manager =
        new("StandFlow.Desktop.Resources.Strings", typeof(Strings).Assembly);

    public static string AppName => Get(nameof(AppName));
    public static string NavDashboard => Get(nameof(NavDashboard));
    public static string NavRoutines => Get(nameof(NavRoutines));
    public static string NavStatistics => Get(nameof(NavStatistics));
    public static string NavHistory => Get(nameof(NavHistory));
    public static string NavSettings => Get(nameof(NavSettings));
    public static string DashboardDescription => Get(nameof(DashboardDescription));
    public static string RoutinesDescription => Get(nameof(RoutinesDescription));
    public static string StatisticsDescription => Get(nameof(StatisticsDescription));
    public static string HistoryDescription => Get(nameof(HistoryDescription));
    public static string SettingsDescription => Get(nameof(SettingsDescription));
    public static string TrayIdle => Get(nameof(TrayIdle));
    public static string TrayRemainingFormat => Get(nameof(TrayRemainingFormat));
    public static string TrayAwaitingFormat => Get(nameof(TrayAwaitingFormat));
    public static string TrayPausedFormat => Get(nameof(TrayPausedFormat));
    public static string TrayTooltipFormat => Get(nameof(TrayTooltipFormat));
    public static string TrayPause => Get(nameof(TrayPause));
    public static string TrayResume => Get(nameof(TrayResume));
    public static string TrayNext => Get(nameof(TrayNext));
    public static string TrayOpenDashboard => Get(nameof(TrayOpenDashboard));
    public static string TraySettings => Get(nameof(TraySettings));
    public static string TrayExit => Get(nameof(TrayExit));
    public static string ErrorDatabaseMessage => Get(nameof(ErrorDatabaseMessage));
    public static string ErrorUnexpectedMessage => Get(nameof(ErrorUnexpectedMessage));
    public static string ErrorFatalMessage => Get(nameof(ErrorFatalMessage));
    public static string ErrorStartupMessage => Get(nameof(ErrorStartupMessage));

    public static string Format(string format, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, format, args);

    private static string Get(string name) =>
        Manager.GetString(name, CultureInfo.InvariantCulture)
        ?? throw new InvalidOperationException($"Falta el texto '{name}' en Strings.resx.");
}
