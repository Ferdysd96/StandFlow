using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Toolkit.Uwp.Notifications;
using StandFlow.Application.Abstractions;

namespace StandFlow.Infrastructure.Platform;

/// <summary>Toasts de Windows. Nunca lanza al llamador; los fallos se registran. Activated puede dispararse en cualquier hilo.</summary>
public sealed class ToastNotificationService : INotificationService, IDisposable
{
    private const string Group = "standflow";
    private readonly ILogger _log;
    private int _disposed;

    public event EventHandler<NotificationActivation>? Activated;

    public ToastNotificationService(ILogger<ToastNotificationService>? logger = null)
    {
        _log = (ILogger?)logger ?? NullLogger.Instance;
        try
        {
            ToastNotificationManagerCompat.OnActivated += OnActivated;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "No se pudo suscribir a la activación de toasts");
        }
    }

    public void Show(NotificationRequest r)
    {
        try
        {
            var builder = new ToastContentBuilder()
                .AddText(r.Title)
                .AddText(r.Body)
                .AddAudio(new ToastAudio { Silent = true });
            foreach (var b in r.Buttons)
            {
                builder.AddButton(new ToastButton()
                    .SetContent(b.Label)
                    .AddArgument("action", b.Action.ToString())
                    .AddArgument("segment", r.SegmentId?.ToString() ?? string.Empty));
            }
            builder.Show(t =>
            {
                t.Tag = r.Tag;
                t.Group = Group;
            });
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "No se pudo mostrar el toast {Tag}", r.Tag);
        }
    }

    public void Remove(string tag)
    {
        try
        {
            ToastNotificationManagerCompat.History.Remove(tag, Group);
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "No se pudo retirar el toast {Tag}", tag);
        }
    }

    private void OnActivated(ToastNotificationActivatedEventArgsCompat e)
    {
        try
        {
            Activated?.Invoke(this, ToastArgs.Parse(e.Argument));
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Fallo al despachar la activación del toast");
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1) return;
        try
        {
            ToastNotificationManagerCompat.OnActivated -= OnActivated;
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "No se pudo desuscribir la activación de toasts");
        }
    }
}
