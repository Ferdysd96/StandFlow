using System.ComponentModel;
using System.Windows.Media;
using System.Windows.Threading;

using H.NotifyIcon;

using StandFlow.Application.Sessions;
using StandFlow.Desktop.Services;
using StandFlow.Domain;

namespace StandFlow.Desktop.Tray;

/// <summary>
/// Icono de bandeja (H.NotifyIcon): tooltip e icono se actualizan en <see cref="SessionService.Changed"/> y cada
/// 30 s; doble clic abre el dashboard. Se usa en el hilo de UI.
/// </summary>
public sealed class TrayService(SessionService session, TrayViewModel viewModel, UiDispatcher ui) : IDisposable
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(30);

    // Se cachea la imagen; el Icon se crea en cada cambio porque TaskbarIcon libera el Icon anterior al reemplazarlo.
    private readonly Dictionary<Color, ImageSource> _images = [];
    private TaskbarIcon? _icon;
    private DispatcherTimer? _timer;
    private Color? _iconColor;
    private bool _disposed;

    public void Show()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_icon is not null) return;

        viewModel.Refresh();
        _icon = new TaskbarIcon
        {
            // H.NotifyIcon propaga su DataContext al menú: debe ser el mismo ViewModel.
            DataContext = viewModel,
            ToolTipText = viewModel.ToolTip,
            ContextMenu = new TrayMenu(viewModel),
            DoubleClickCommand = viewModel.OpenDashboardCommand,
            NoLeftClickDelay = true,
        };
        UpdateIcon();
        _icon.ForceCreate(enablesEfficiencyMode: false);

        viewModel.PropertyChanged += OnViewModelChanged;
        session.Changed += OnSessionChanged;

        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = RefreshInterval };
        _timer.Tick += OnTimerTick;
        _timer.Start();
    }

    private void OnSessionChanged(object? sender, EventArgs e) => ui.Post(viewModel.Refresh);

    private void OnTimerTick(object? sender, EventArgs e) => viewModel.Tick();

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_icon is null) return;
        switch (e.PropertyName)
        {
            case nameof(TrayViewModel.ToolTip):
                _icon.ToolTipText = viewModel.ToolTip;
                break;
            case nameof(TrayViewModel.IconActivity):
                UpdateIcon();
                break;
        }
    }

    private void UpdateIcon()
    {
        var color = ColorFor(viewModel.IconActivity);
        if (_icon is null || _iconColor == color) return;
        if (!_images.TryGetValue(color, out var image))
        {
            image = TrayIconFactory.Create(color);
            _images[color] = image;
        }

        _icon.Icon = TrayIconFactory.ToIcon(image);
        _iconColor = color;
    }

    private static Color ColorFor(ActivityType? activity)
    {
        var key = activity switch
        {
            ActivityType.Sitting => "SittingColor",
            ActivityType.Standing => "StandingColor",
            ActivityType.Movement => "MovementColor",
            _ => "PausedColor",
        };
        return (Color)System.Windows.Application.Current.FindResource(key);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        session.Changed -= OnSessionChanged;
        viewModel.PropertyChanged -= OnViewModelChanged;
        _timer?.Stop();
        var current = _icon?.Icon;
        _icon?.Dispose();
        current?.Dispose();
        _icon = null;
        _images.Clear();
    }
}
