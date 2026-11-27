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
    public static string ActivitySitting => Get(nameof(ActivitySitting));
    public static string ActivityStanding => Get(nameof(ActivityStanding));
    public static string ActivityMovement => Get(nameof(ActivityMovement));
    public static string MinutesFormat => Get(nameof(MinutesFormat));
    public static string DurationHoursFormat => Get(nameof(DurationHoursFormat));
    public static string MovementOff => Get(nameof(MovementOff));
    public static string BadgeActive => Get(nameof(BadgeActive));
    public static string BadgeBuiltIn => Get(nameof(BadgeBuiltIn));
    public static string RoutinesProfilesHeader => Get(nameof(RoutinesProfilesHeader));
    public static string RoutinesNewProfile => Get(nameof(RoutinesNewProfile));
    public static string ActionUse => Get(nameof(ActionUse));
    public static string ActionEdit => Get(nameof(ActionEdit));
    public static string ActionDuplicate => Get(nameof(ActionDuplicate));
    public static string ActionDelete => Get(nameof(ActionDelete));
    public static string ActionSave => Get(nameof(ActionSave));
    public static string ActionCancel => Get(nameof(ActionCancel));
    public static string ActionActivate => Get(nameof(ActionActivate));
    public static string UseFormat => Get(nameof(UseFormat));
    public static string EditFormat => Get(nameof(EditFormat));
    public static string DuplicateFormat => Get(nameof(DuplicateFormat));
    public static string DeleteFormat => Get(nameof(DeleteFormat));
    public static string ProfileCardFormat => Get(nameof(ProfileCardFormat));
    public static string EditorNewTitle => Get(nameof(EditorNewTitle));
    public static string EditorEditTitle => Get(nameof(EditorEditTitle));
    public static string EditorName => Get(nameof(EditorName));
    public static string EditorSitting => Get(nameof(EditorSitting));
    public static string EditorStanding => Get(nameof(EditorStanding));
    public static string EditorMovement => Get(nameof(EditorMovement));
    public static string EditorMovementEnabled => Get(nameof(EditorMovementEnabled));
    public static string EditorSave => Get(nameof(EditorSave));
    public static string DeleteTitle => Get(nameof(DeleteTitle));
    public static string DeleteMessageFormat => Get(nameof(DeleteMessageFormat));
    public static string ScheduleHeader => Get(nameof(ScheduleHeader));
    public static string ScheduleDays => Get(nameof(ScheduleDays));
    public static string ScheduleStart => Get(nameof(ScheduleStart));
    public static string ScheduleEnd => Get(nameof(ScheduleEnd));
    public static string DayMonday => Get(nameof(DayMonday));
    public static string DayTuesday => Get(nameof(DayTuesday));
    public static string DayWednesday => Get(nameof(DayWednesday));
    public static string DayThursday => Get(nameof(DayThursday));
    public static string DayFriday => Get(nameof(DayFriday));
    public static string DaySaturday => Get(nameof(DaySaturday));
    public static string DaySunday => Get(nameof(DaySunday));
    public static string DayMondayShort => Get(nameof(DayMondayShort));
    public static string DayTuesdayShort => Get(nameof(DayTuesdayShort));
    public static string DayWednesdayShort => Get(nameof(DayWednesdayShort));
    public static string DayThursdayShort => Get(nameof(DayThursdayShort));
    public static string DayFridayShort => Get(nameof(DayFridayShort));
    public static string DaySaturdayShort => Get(nameof(DaySaturdayShort));
    public static string DaySundayShort => Get(nameof(DaySundayShort));
    public static string GoalsHeader => Get(nameof(GoalsHeader));
    public static string GoalStanding => Get(nameof(GoalStanding));
    public static string GoalMovement => Get(nameof(GoalMovement));
    public static string ScheduleSave => Get(nameof(ScheduleSave));
    public static string ScheduleSavedMessage => Get(nameof(ScheduleSavedMessage));
    public static string SettingsSavedMessage => Get(nameof(SettingsSavedMessage));
    public static string EstimateHeader => Get(nameof(EstimateHeader));
    public static string EstimateBasisActive => Get(nameof(EstimateBasisActive));
    public static string EstimateBasisEditing => Get(nameof(EstimateBasisEditing));
    public static string EstimateWorkdayFormat => Get(nameof(EstimateWorkdayFormat));
    public static string EstimateLineFormat => Get(nameof(EstimateLineFormat));
    public static string EstimateMeets => Get(nameof(EstimateMeets));
    public static string EstimateNotMeets => Get(nameof(EstimateNotMeets));
    public static string EstimateInvalid => Get(nameof(EstimateInvalid));
    public static string SettingsAppearance => Get(nameof(SettingsAppearance));
    public static string SettingsTheme => Get(nameof(SettingsTheme));
    public static string ThemeSystem => Get(nameof(ThemeSystem));
    public static string ThemeLight => Get(nameof(ThemeLight));
    public static string ThemeDark => Get(nameof(ThemeDark));
    public static string SettingsTransition => Get(nameof(SettingsTransition));
    public static string TransitionManual => Get(nameof(TransitionManual));
    public static string TransitionAuto => Get(nameof(TransitionAuto));
    public static string AutoTransitionTitle => Get(nameof(AutoTransitionTitle));
    public static string AutoTransitionMessage => Get(nameof(AutoTransitionMessage));
    public static string SettingsNotifications => Get(nameof(SettingsNotifications));
    public static string SettingsSoundEnabled => Get(nameof(SettingsSoundEnabled));
    public static string SettingsVolume => Get(nameof(SettingsVolume));
    public static string SettingsTestSound => Get(nameof(SettingsTestSound));
    public static string SettingsEarlyReminder => Get(nameof(SettingsEarlyReminder));
    public static string SettingsSnooze => Get(nameof(SettingsSnooze));
    public static string SettingsNotifyOutside => Get(nameof(SettingsNotifyOutside));
    public static string SettingsInactivity => Get(nameof(SettingsInactivity));
    public static string SettingsIdleAutoPause => Get(nameof(SettingsIdleAutoPause));
    public static string SettingsIdleThreshold => Get(nameof(SettingsIdleThreshold));
    public static string SettingsSystem => Get(nameof(SettingsSystem));
    public static string SettingsPauseOnLock => Get(nameof(SettingsPauseOnLock));
    public static string SettingsStartWithWindows => Get(nameof(SettingsStartWithWindows));
    public static string SettingsMinimizeToTray => Get(nameof(SettingsMinimizeToTray));
    public static string SettingsData => Get(nameof(SettingsData));
    public static string SettingsOpenData => Get(nameof(SettingsOpenData));
    public static string SettingsOpenLogs => Get(nameof(SettingsOpenLogs));
    public static string SettingsSaveButton => Get(nameof(SettingsSaveButton));
    public static string ErrorSaveFailed => Get(nameof(ErrorSaveFailed));
    public static string ErrorOpenFolderFormat => Get(nameof(ErrorOpenFolderFormat));

    public static string Format(string format, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, format, args);

    private static string Get(string name) =>
        Manager.GetString(name, CultureInfo.InvariantCulture)
        ?? throw new InvalidOperationException($"Falta el texto '{name}' en Strings.resx.");
}
