using System.Globalization;

using StandFlow.Application.Abstractions;
using StandFlow.Application.Resources;
using StandFlow.Domain;
using StandFlow.Domain.Entities;
using StandFlow.Domain.Timer;

namespace StandFlow.Application.Sessions;

/// <summary>Arma el contenido de los toasts (§8) con los textos de <c>Messages.resx</c>.</summary>
public static class NotificationComposer
{
    public const string GoalTag = "goal";
    public const string StartPromptTag = "start-prompt";
    public const string EndPromptTag = "end-prompt";

    /// <summary>Tag de los toasts de un segmento: cada toast nuevo del segmento reemplaza al anterior.</summary>
    public static string SegmentTag(Guid segmentId) => $"seg-{segmentId}";

    /// <summary>Nombre para mostrar de la actividad (Sentado, De pie, Movimiento).</summary>
    public static string ActivityName(ActivityType t) => t switch
    {
        ActivityType.Sitting => Messages.ActivitySitting,
        ActivityType.Standing => Messages.ActivityStanding,
        ActivityType.Movement => Messages.ActivityMovement,
        _ => throw new ArgumentOutOfRangeException(nameof(t), t, null),
    };

    /// <summary>
    /// Toast de un aviso del motor, o null si el tipo no tiene toast.
    /// </summary>
    /// <param name="elapsed">Tiempo activo de la actividad que termina (para "Llevas {min} min sentado.").</param>
    public static NotificationRequest? Compose(NotificationDue due, UserSettings s, RoutineDurations d, TimeSpan elapsed)
    {
        var tag = SegmentTag(due.SegmentId);
        switch (due.Kind)
        {
            case NotificationKind.EarlyReminder:
                return new NotificationRequest(
                    NotificationCategory.EarlyReminder,
                    Format(Messages.EarlyReminderTitle, s.EarlyReminderMinutes, ActivityName(due.Next)),
                    "",
                    tag,
                    due.SegmentId,
                    [],
                    SoundCue.Reminder);

            case NotificationKind.TransitionDue:
            case NotificationKind.TransitionReminder:
            {
                var reminder = due.Kind == NotificationKind.TransitionReminder;
                var (title, body) = TransitionTexts(due, d, elapsed);
                var extend = new NotificationButton(Messages.ButtonExtend5, NotificationAction.Extend5);
                // En modo Auto el motor ya pasó a la actividad siguiente: confirmar o posponer no harían nada.
                IReadOnlyList<NotificationButton> buttons = s.TransitionMode == TransitionMode.Auto
                    ? [extend]
                    :
                    [
                        new NotificationButton(Messages.ButtonConfirm, NotificationAction.Confirm),
                        new NotificationButton(Format(Messages.ButtonSnooze, s.SnoozeMinutes), NotificationAction.Snooze),
                        extend,
                    ];
                return new NotificationRequest(
                    NotificationCategory.Transition,
                    title,
                    reminder ? Messages.TransitionReminderBody : body,
                    tag,
                    due.SegmentId,
                    buttons,
                    reminder ? SoundCue.Reminder : SoundCue.Transition);
            }

            default:
                return null;
        }
    }

    public static NotificationRequest Goal(int goalMinutes) => new(
        NotificationCategory.Goal,
        Messages.GoalTitle,
        Format(Messages.GoalBody, goalMinutes),
        GoalTag,
        null,
        [],
        SoundCue.Goal);

    public static NotificationRequest StartPrompt(TimeOnly workStart) => new(
        NotificationCategory.StartPrompt,
        Messages.StartPromptTitle,
        Format(Messages.StartPromptBody, workStart.ToString("HH:mm", CultureInfo.InvariantCulture)),
        StartPromptTag,
        null,
        [new NotificationButton(Messages.ButtonStartDay, NotificationAction.StartDay)],
        SoundCue.Reminder);

    public static NotificationRequest EndPrompt(TimeOnly workEnd) => new(
        NotificationCategory.EndPrompt,
        Messages.EndPromptTitle,
        Format(Messages.EndPromptBody, workEnd.ToString("HH:mm", CultureInfo.InvariantCulture)),
        EndPromptTag,
        null,
        [
            new NotificationButton(Messages.ButtonEndDay, NotificationAction.EndDay),
            new NotificationButton(Messages.ButtonKeepWorking, NotificationAction.KeepWorking),
        ],
        SoundCue.Reminder);

    /// <summary>Título del aviso de transición hacia <paramref name="next"/> (el mismo del toast y del banner del dashboard).</summary>
    public static string TransitionTitle(ActivityType next, RoutineDurations d) => next switch
    {
        ActivityType.Standing => Messages.TransitionToStandingTitle,
        ActivityType.Sitting => Messages.TransitionToSittingTitle,
        ActivityType.Movement => Format(Messages.TransitionToMovementTitle, WholeMinutes(d.Movement)),
        _ => throw new ArgumentOutOfRangeException(nameof(next), next, null),
    };

    private static (string Title, string Body) TransitionTexts(NotificationDue due, RoutineDurations d, TimeSpan elapsed) =>
        (TransitionTitle(due.Next, d), due.Next switch
        {
            ActivityType.Standing => Format(Messages.TransitionToStandingBody, WholeMinutes(elapsed)),
            ActivityType.Sitting => Format(Messages.TransitionToSittingBody, ActivityName(due.Current)),
            ActivityType.Movement => Messages.TransitionToMovementBody,
            _ => throw new ArgumentOutOfRangeException(nameof(due), due.Next, null),
        });

    private static int WholeMinutes(TimeSpan t) => (int)Math.Round(t.TotalMinutes, MidpointRounding.AwayFromZero);

    /// <summary>Misma cultura que el resto de textos de usuario (<see cref="Messages.Format"/>).</summary>
    private static string Format(string template, params object[] args) => Messages.Format(template, args);
}
