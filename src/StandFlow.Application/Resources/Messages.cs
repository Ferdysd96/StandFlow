using System.Globalization;
using System.Resources;

namespace StandFlow.Application.Resources;

/// <summary>Acceso tipado a los textos de notificación de <c>Messages.resx</c> (recurso neutro, en inglés; el español y los demás idiomas están en archivos satélite <c>*.xx.resx</c>).</summary>
internal static class Messages
{
    private static readonly ResourceManager Manager =
        new("StandFlow.Application.Resources.Messages", typeof(Messages).Assembly);

    public static string TransitionToStandingTitle => Get(nameof(TransitionToStandingTitle));
    public static string TransitionToStandingBody => Get(nameof(TransitionToStandingBody));
    public static string TransitionToSittingTitle => Get(nameof(TransitionToSittingTitle));
    public static string TransitionToSittingBody => Get(nameof(TransitionToSittingBody));
    public static string TransitionToMovementTitle => Get(nameof(TransitionToMovementTitle));
    public static string TransitionToMovementBody => Get(nameof(TransitionToMovementBody));
    public static string TransitionReminderBody => Get(nameof(TransitionReminderBody));
    public static string EarlyReminderTitle => Get(nameof(EarlyReminderTitle));
    public static string GoalTitle => Get(nameof(GoalTitle));
    public static string GoalBody => Get(nameof(GoalBody));
    public static string StartPromptTitle => Get(nameof(StartPromptTitle));
    public static string StartPromptBody => Get(nameof(StartPromptBody));
    public static string EndPromptTitle => Get(nameof(EndPromptTitle));
    public static string EndPromptBody => Get(nameof(EndPromptBody));
    public static string ButtonConfirm => Get(nameof(ButtonConfirm));
    public static string ButtonSnooze => Get(nameof(ButtonSnooze));
    public static string ButtonExtend5 => Get(nameof(ButtonExtend5));
    public static string ButtonStartDay => Get(nameof(ButtonStartDay));
    public static string ButtonEndDay => Get(nameof(ButtonEndDay));
    public static string ButtonKeepWorking => Get(nameof(ButtonKeepWorking));
    public static string ActivitySitting => Get(nameof(ActivitySitting));
    public static string ActivityStanding => Get(nameof(ActivityStanding));
    public static string ActivityMovement => Get(nameof(ActivityMovement));
    public static string SettingsVolumeRange => Get(nameof(SettingsVolumeRange));
    public static string SettingsEarlyReminderRange => Get(nameof(SettingsEarlyReminderRange));
    public static string SettingsSnoozeRange => Get(nameof(SettingsSnoozeRange));
    public static string SettingsIdleRange => Get(nameof(SettingsIdleRange));
    public static string SettingsStandingGoalRange => Get(nameof(SettingsStandingGoalRange));
    public static string SettingsMovementGoalRange => Get(nameof(SettingsMovementGoalRange));
    public static string SettingsInvalidTransition => Get(nameof(SettingsInvalidTransition));
    public static string SettingsInvalidTheme => Get(nameof(SettingsInvalidTheme));
    public static string SettingsInvalidHours => Get(nameof(SettingsInvalidHours));
    public static string SettingsNoWorkDays => Get(nameof(SettingsNoWorkDays));
    public static string SettingsNameTooLongFormat => Get(nameof(SettingsNameTooLongFormat));
    public static string ProfileActiveSettingsMissing => Get(nameof(ProfileActiveSettingsMissing));
    public static string ProfileActiveMissing => Get(nameof(ProfileActiveMissing));
    public static string ProfileNotFound => Get(nameof(ProfileNotFound));
    public static string ProfileBuiltInReadOnly => Get(nameof(ProfileBuiltInReadOnly));
    public static string ProfileCannotDeleteActive => Get(nameof(ProfileCannotDeleteActive));
    public static string ProfileNameLengthFormat => Get(nameof(ProfileNameLengthFormat));
    public static string ProfileNameDuplicate => Get(nameof(ProfileNameDuplicate));
    public static string ProfileDurationRangeFormat => Get(nameof(ProfileDurationRangeFormat));
    public static string ProfileCopySuffix => Get(nameof(ProfileCopySuffix));
    public static string ProfileCopySuffixNumberedFormat => Get(nameof(ProfileCopySuffixNumberedFormat));
    public static string ProfileNameBeginner => Get(nameof(ProfileNameBeginner));
    public static string ProfileNameBalanced => Get(nameof(ProfileNameBalanced));
    public static string ProfileNameModerate => Get(nameof(ProfileNameModerate));
    public static string ProfileNameCustom => Get(nameof(ProfileNameCustom));
    public static string CsvColumns => Get(nameof(CsvColumns));
    public static string CsvYes => Get(nameof(CsvYes));
    public static string CsvNo => Get(nameof(CsvNo));
    public static string CsvStatusCompleted => Get(nameof(CsvStatusCompleted));
    public static string CsvStatusEndedEarly => Get(nameof(CsvStatusEndedEarly));
    public static string CsvStatusSkipped => Get(nameof(CsvStatusSkipped));
    public static string CsvStatusInterrupted => Get(nameof(CsvStatusInterrupted));
    public static string CsvStatusInProgress => Get(nameof(CsvStatusInProgress));
    public static string CsvReasonPlannedTransition => Get(nameof(CsvReasonPlannedTransition));
    public static string CsvReasonAutoTransition => Get(nameof(CsvReasonAutoTransition));
    public static string CsvReasonSkip => Get(nameof(CsvReasonSkip));
    public static string CsvReasonManualSwitch => Get(nameof(CsvReasonManualSwitch));
    public static string CsvReasonReset => Get(nameof(CsvReasonReset));
    public static string CsvReasonDayEnded => Get(nameof(CsvReasonDayEnded));
    public static string CsvReasonDayAutoEnded => Get(nameof(CsvReasonDayAutoEnded));
    public static string CsvReasonRecoveredAfterCrash => Get(nameof(CsvReasonRecoveredAfterCrash));

    /// <summary>Da formato con la cultura de formatos actual (los números salen como los espera el usuario).</summary>
    public static string Format(string template, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, template, args);

    private static string Get(string name) =>
        Manager.GetString(name, CultureInfo.CurrentUICulture)
        ?? throw new InvalidOperationException($"Falta el texto '{name}' en Messages.resx.");
}
