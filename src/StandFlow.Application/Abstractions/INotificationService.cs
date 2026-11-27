namespace StandFlow.Application.Abstractions;

public enum NotificationAction { Confirm, Snooze, Extend5, StartDay, EndDay, KeepWorking, Open }

public record NotificationButton(string Label, NotificationAction Action);

public enum NotificationCategory { Transition, EarlyReminder, Goal, StartPrompt, EndPrompt }

/// <param name="Tag">Un toast nuevo con el mismo tag reemplaza al anterior.</param>
/// <param name="SegmentId">Segmento al que pertenecen los botones; null si no aplica.</param>
public record NotificationRequest(
    NotificationCategory Category,
    string Title,
    string Body,
    string Tag,
    Guid? SegmentId,
    IReadOnlyList<NotificationButton> Buttons,
    SoundCue Sound);

public record NotificationActivation(NotificationAction Action, Guid? SegmentId);

/// <summary>
/// Toasts del sistema. SessionService llama a <see cref="Show"/> y <see cref="Remove"/> fuera de su semáforo, pero
/// en el hilo del comando o del timer: las implementaciones no deben bloquear (encolar al dispatcher, no esperar).
/// </summary>
public interface INotificationService
{
    void Show(NotificationRequest r);
    void Remove(string tag);
    event EventHandler<NotificationActivation>? Activated;
}
