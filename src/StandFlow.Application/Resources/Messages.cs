using System.Globalization;
using System.Resources;

namespace StandFlow.Application.Resources;

/// <summary>Acceso tipado a los textos de notificación de <c>Messages.resx</c> (recurso neutro, en español).</summary>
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

    private static string Get(string name) =>
        Manager.GetString(name, CultureInfo.InvariantCulture)
        ?? throw new InvalidOperationException($"Falta el texto '{name}' en Messages.resx.");
}
