using Microsoft.Toolkit.Uwp.Notifications;
using StandFlow.Application.Abstractions;

namespace StandFlow.Infrastructure.Platform;

internal static class ToastArgs
{
    public static string Format(NotificationAction action, Guid? segmentId)
        => new ToastArguments()
            .Add("action", action.ToString())
            .Add("segment", segmentId?.ToString() ?? string.Empty)
            .ToString();

    /// <summary>Argumentos vacíos o inválidos (clic en el cuerpo del toast) equivalen a <see cref="NotificationAction.Open"/>.</summary>
    public static NotificationActivation Parse(string? raw)
    {
        var action = NotificationAction.Open;
        Guid? segment = null;
        try
        {
            var args = ToastArguments.Parse(raw ?? string.Empty);
            if (args.TryGetValue("action", out var a) && Enum.TryParse<NotificationAction>(a, out var parsed)
                && Enum.IsDefined(parsed))
                action = parsed;
            if (args.TryGetValue("segment", out var s) && Guid.TryParse(s, out var g))
                segment = g;
        }
        catch (Exception)
        {
            // argumentos mal formados: se trata como apertura simple
        }
        return new NotificationActivation(action, action == NotificationAction.Open ? null : segment);
    }
}
