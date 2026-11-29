using System.ComponentModel;
using System.Diagnostics;
using System.IO;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

using StandFlow.Application;
using StandFlow.Application.Abstractions;
using StandFlow.Application.Localization;
using StandFlow.Application.Settings;
using StandFlow.Desktop.Hosting;
using StandFlow.Desktop.Resources;
using StandFlow.Desktop.Services;
using StandFlow.Domain;
using StandFlow.Domain.Entities;
using StandFlow.Infrastructure;

namespace StandFlow.Desktop.ViewModels;

/// <summary>Opción de un selector (valor + texto en español).</summary>
public sealed record Option<T>(T Value, string Label);

/// <summary>
/// Configuración: todo lo de UserSettings salvo horario/objetivos (Rutinas) y perfil activo. Guardado explícito;
/// el tema se aplica al guardar (App reacciona a <see cref="SettingsService.Changed"/>).
/// </summary>
public sealed partial class SettingsViewModel(
    SettingsService settings,
    ISoundPlayer sound,
    DialogService dialogs,
    AppPaths paths,
    UiDispatcher ui,
    LanguageService language,
    AppLifetime lifetime,
    ILogger<SettingsViewModel> logger) : SectionViewModel(Strings.NavSettings, Strings.SettingsDescription)
{
    private static readonly HashSet<string> Fields =
    [
        nameof(SelectedTheme), nameof(SelectedTransition), nameof(SoundEnabled), nameof(SoundVolume),
        nameof(EarlyReminderMinutes), nameof(SnoozeMinutes), nameof(NotifyOutsideWorkHours), nameof(IdleAutoPause),
        nameof(IdleThresholdMinutes), nameof(PauseOnLock), nameof(StartWithWindows), nameof(MinimizeToTrayOnClose),
        nameof(DisplayName), nameof(SelectedLanguage),
    ];

    private bool _attached;
    private bool _loading;
    private bool _reverting;
    private int _version;

    public IReadOnlyList<Option<AppTheme>> Themes { get; } =
    [
        new(AppTheme.System, Strings.ThemeSystem),
        new(AppTheme.Light, Strings.ThemeLight),
        new(AppTheme.Dark, Strings.ThemeDark),
    ];

    public IReadOnlyList<Option<TransitionMode>> Transitions { get; } =
    [
        new(TransitionMode.ManualConfirm, Strings.TransitionManual),
        new(TransitionMode.Auto, Strings.TransitionAuto),
    ];

    public IReadOnlyList<Option<string>> Languages { get; } =
    [
        new(LocalizationService.Automatic, Strings.LanguageAutomatic),
        new("en", "English"),
        new("de", "Deutsch"),
        new("es", "Español"),
        new("fr", "Français"),
        new("pt-BR", "Português (Brasil)"),
    ];

    [ObservableProperty] private Option<AppTheme>? _selectedTheme;
    [ObservableProperty] private Option<TransitionMode>? _selectedTransition;
    [ObservableProperty] private Option<string>? _selectedLanguage;

    /// <summary>El idioma guardado difiere del aplicado en esta ejecución: hay que reiniciar.</summary>
    [ObservableProperty] private bool _restartRequired;
    [ObservableProperty] private bool _soundEnabled = true;
    [ObservableProperty] private double _soundVolume = 70;
    [ObservableProperty] private double? _earlyReminderMinutes = 1;
    [ObservableProperty] private double? _snoozeMinutes = 5;
    [ObservableProperty] private bool _notifyOutsideWorkHours;
    [ObservableProperty] private bool _idleAutoPause = true;
    [ObservableProperty] private double? _idleThresholdMinutes = 5;
    [ObservableProperty] private bool _pauseOnLock = true;
    [ObservableProperty] private bool _startWithWindows = true;
    [ObservableProperty] private bool _minimizeToTrayOnClose = true;
    [ObservableProperty] private string _displayName = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private bool _isDirty;

    [ObservableProperty] private bool _hasError;
    [ObservableProperty] private string _errorMessage = "";
    [ObservableProperty] private bool _hasNotice;
    [ObservableProperty] private string _noticeMessage = "";

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_loading || _reverting || e.PropertyName is null || !Fields.Contains(e.PropertyName)) return;
        _version++;
        if (!IsDirty) IsDirty = true;
        HasNotice = false;
    }

    partial void OnSelectedTransitionChanged(Option<TransitionMode>? oldValue, Option<TransitionMode>? newValue)
    {
        if (_loading || _reverting || newValue?.Value != TransitionMode.Auto) return;
        _ = ConfirmAutoAsync(oldValue, IsDirty);
    }

    private async Task ConfirmAutoAsync(Option<TransitionMode>? previous, bool wasDirty)
    {
        var ok = false;
        try
        {
            ok = await dialogs.ConfirmAsync(
                Strings.AutoTransitionTitle, Strings.AutoTransitionMessage, Strings.ActionActivate, Strings.ActionCancel);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo mostrar la confirmación de transición automática.");
        }

        if (ok) return;

        _reverting = true;
        try { SelectedTransition = previous ?? Transitions[0]; }
        finally { _reverting = false; }
        IsDirty = wasDirty;
    }

    /// <summary>Se llama desde <c>Loaded</c> de la página. Idempotente.</summary>
    public async Task AttachAsync()
    {
        if (_attached) return;
        _attached = true;
        settings.Changed += OnSettingsChanged;
        var s = await Background.RunAsync(settings.GetAsync);
        if (_attached && !IsDirty) Apply(s);
    }

    /// <summary>Se llama desde <c>Unloaded</c> de la página.</summary>
    public void Detach()
    {
        if (!_attached) return;
        _attached = false;
        settings.Changed -= OnSettingsChanged;
    }

    private void OnSettingsChanged(object? sender, UserSettings s) => ui.Post(() =>
    {
        // No se pisan ediciones sin guardar del usuario.
        if (_attached && !IsDirty) Apply(s);
    });

    private void Apply(UserSettings s)
    {
        _loading = true;
        try
        {
            SelectedTheme = Themes.First(o => o.Value == s.Theme);
            SelectedTransition = Transitions.First(o => o.Value == s.TransitionMode);
            SelectedLanguage = Languages.First(o => o.Value == LocalizationService.Normalize(s.Language));
            RestartRequired = IsRestartRequired(s.Language);
            SoundEnabled = s.SoundEnabled;
            SoundVolume = s.SoundVolume;
            EarlyReminderMinutes = s.EarlyReminderMinutes;
            SnoozeMinutes = s.SnoozeMinutes;
            NotifyOutsideWorkHours = s.NotifyOutsideWorkHours;
            IdleAutoPause = s.IdleAutoPause;
            IdleThresholdMinutes = s.IdleThresholdMinutes;
            PauseOnLock = s.PauseOnLock;
            StartWithWindows = s.StartWithWindows;
            MinimizeToTrayOnClose = s.MinimizeToTrayOnClose;
            DisplayName = s.DisplayName;
            IsDirty = false;
        }
        finally { _loading = false; }
    }

    private bool CanSave() => IsDirty;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        HasError = false;
        HasNotice = false;
        var version = _version;
        var theme = SelectedTheme?.Value ?? AppTheme.System;
        var transition = SelectedTransition?.Value ?? TransitionMode.ManualConfirm;
        var soundEnabled = SoundEnabled;
        var volume = (int)Math.Round(SoundVolume);
        var early = ToInt(EarlyReminderMinutes);
        var snooze = ToInt(SnoozeMinutes);
        var outside = NotifyOutsideWorkHours;
        var idle = IdleAutoPause;
        var threshold = ToInt(IdleThresholdMinutes);
        var onLock = PauseOnLock;
        var autostart = StartWithWindows;
        var tray = MinimizeToTrayOnClose;
        var displayName = DisplayName;
        var languageSetting = SelectedLanguage?.Value ?? LocalizationService.Automatic;

        try
        {
            await Background.RunAsync(async () =>
            {
                // Se parte de lo guardado para no pisar horario/objetivos que edita la página de Rutinas.
                var s = await settings.GetAsync();
                s.Theme = theme;
                s.TransitionMode = transition;
                s.SoundEnabled = soundEnabled;
                s.SoundVolume = volume;
                s.EarlyReminderMinutes = early;
                s.SnoozeMinutes = snooze;
                s.NotifyOutsideWorkHours = outside;
                s.IdleAutoPause = idle;
                s.IdleThresholdMinutes = threshold;
                s.PauseOnLock = onLock;
                s.StartWithWindows = autostart;
                s.MinimizeToTrayOnClose = tray;
                s.DisplayName = displayName;
                s.Language = languageSetting;
                await settings.SaveAsync(s);
            });
            // Si el usuario siguió editando durante el guardado, el formulario sigue modificado.
            if (version == _version) IsDirty = false;
            NoticeMessage = Strings.SettingsSavedMessage;
            HasNotice = true;
            RestartRequired = IsRestartRequired(languageSetting);
        }
        catch (ValidationException ex)
        {
            ErrorMessage = string.Join(Environment.NewLine, ex.Errors);
            HasError = true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo guardar la configuración.");
            ErrorMessage = Strings.ErrorSaveFailed;
            HasError = true;
        }
    }

    [RelayCommand]
    private Task TestSoundAsync()
    {
        var volume = (int)Math.Round(SoundVolume);
        return Background.RunAsync(() =>
        {
            sound.Play(SoundCue.Transition, volume);
            return Task.CompletedTask;
        });
    }

    private bool IsRestartRequired(string? setting) => language.Resolve(setting) != language.ActiveCode;

    [RelayCommand]
    private Task RestartAsync() => lifetime.RequestRestartAsync();

    [RelayCommand]
    private void OpenDataFolder() => OpenFolder(paths.DataDirectory);

    [RelayCommand]
    private void OpenLogsFolder() => OpenFolder(paths.LogsDirectory);

    /// <summary>Página de patrocinio de GitHub. Solo se abre en el navegador; la app no hace llamadas de red.</summary>
    public const string SponsorUrl = "https://github.com/sponsors/Ferdysd96";

    [RelayCommand]
    private void OpenSponsor()
    {
        try
        {
            Process.Start(new ProcessStartInfo(SponsorUrl) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo abrir la página de patrocinio.");
            ErrorMessage = Strings.ErrorCommandFailed;
            HasError = true;
        }
    }

    private void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo abrir la carpeta {Path}.", path);
            ErrorMessage = Strings.Format(Strings.ErrorOpenFolderFormat, path);
            HasError = true;
        }
    }

    private static int ToInt(double? v) => v is null ? 0 : (int)Math.Round(v.Value);
}
