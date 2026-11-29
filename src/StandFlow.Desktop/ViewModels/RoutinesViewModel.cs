using System.Collections.ObjectModel;
using System.ComponentModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

using StandFlow.Application;
using StandFlow.Application.Profiles;
using StandFlow.Application.Settings;
using StandFlow.Desktop.Resources;
using StandFlow.Desktop.Services;
using StandFlow.Domain;
using StandFlow.Domain.Entities;
using StandFlow.Domain.Policies;
using StandFlow.Domain.Timer;

namespace StandFlow.Desktop.ViewModels;

/// <summary>
/// Rutinas: perfiles (CRUD), horario/objetivos (viven en UserSettings, con su propio "Guardar") y estimación en vivo.
/// Todas las llamadas a Application pasan por <see cref="Background"/>; el resultado se aplica en el hilo de UI.
/// </summary>
public sealed partial class RoutinesViewModel(
    ProfileService profiles,
    SettingsService settings,
    DialogService dialogs,
    UiDispatcher ui,
    ILogger<RoutinesViewModel> logger) : SectionViewModel(Strings.NavRoutines, Strings.RoutinesDescription)
{
    private static readonly HashSet<string> ScheduleFields =
    [
        nameof(Monday), nameof(Tuesday), nameof(Wednesday), nameof(Thursday), nameof(Friday), nameof(Saturday), nameof(Sunday),
        nameof(WorkStart), nameof(WorkEnd), nameof(StandingGoal), nameof(MovementGoal),
    ];

    private static readonly HashSet<string> EstimateFields =
    [
        nameof(WorkStart), nameof(WorkEnd), nameof(StandingGoal),
        nameof(EditSitting), nameof(EditStanding), nameof(EditMovement), nameof(EditMovementEnabled), nameof(IsEditing),
    ];

    private bool _attached;
    private bool _loading;
    private int _profilesVersion;
    private int _scheduleVersion;
    private RoutineDurations _activeDurations = RoutineDurations.Moderate;
    private string _activeName = "";
    private Guid? _editId;
    /// <summary>Perfil en edición (null al crear): su nombre guardado y mostrado sirven para no persistir la traducción.</summary>
    private ProfileItem? _editItem;

    public ObservableCollection<ProfileItem> Profiles { get; } = [];

    public ObservableCollection<TimeOnly> Times { get; } = new(BuildTimes());

    // Feedback.
    [ObservableProperty] private bool _hasError;
    [ObservableProperty] private string _errorMessage = "";
    [ObservableProperty] private bool _hasNotice;
    [ObservableProperty] private string _noticeMessage = "";

    // Editor de perfil.
    [ObservableProperty] private bool _isEditing;
    [ObservableProperty] private string _editorTitle = Strings.EditorNewTitle;
    [ObservableProperty] private string _editName = "";
    [ObservableProperty] private double? _editSitting = 60;
    [ObservableProperty] private double? _editStanding = 30;
    [ObservableProperty] private double? _editMovement = 5;
    [ObservableProperty] private bool _editMovementEnabled = true;

    // Horario y objetivos.
    [ObservableProperty] private bool _monday;
    [ObservableProperty] private bool _tuesday;
    [ObservableProperty] private bool _wednesday;
    [ObservableProperty] private bool _thursday;
    [ObservableProperty] private bool _friday;
    [ObservableProperty] private bool _saturday;
    [ObservableProperty] private bool _sunday;
    [ObservableProperty] private TimeOnly _workStart = new(9, 0);
    [ObservableProperty] private TimeOnly _workEnd = new(18, 0);
    [ObservableProperty] private double? _standingGoal = 120;
    [ObservableProperty] private double? _movementGoal = 0;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveScheduleCommand))]
    private bool _isScheduleDirty;

    // Estimación.
    [ObservableProperty] private bool _estimateValid;
    [ObservableProperty] private string _estimateBasis = "";
    [ObservableProperty] private string _estimateWorkday = "";
    [ObservableProperty] private string _estimateSitting = "";
    [ObservableProperty] private string _estimateStanding = "";
    [ObservableProperty] private string _estimateMovement = "";
    [ObservableProperty] private bool _estimateMeetsGoal;
    [ObservableProperty] private string _estimateGoalText = "";

    public string EstimateInvalidText => Strings.EstimateInvalid;

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        var name = e.PropertyName;
        if (name is null) return;
        if (!_loading && ScheduleFields.Contains(name))
        {
            HasNotice = false;
            _scheduleVersion++;
            if (!IsScheduleDirty) IsScheduleDirty = true;
        }

        if (EstimateFields.Contains(name)) RecalculateEstimate();
    }

    /// <summary>Se llama desde <c>Loaded</c> de la página: suscribe y carga. Idempotente.</summary>
    public async Task AttachAsync()
    {
        if (_attached) return;
        _attached = true;
        profiles.Changed += OnProfilesChanged;
        settings.Changed += OnSettingsChanged;
        await Task.WhenAll(ReloadProfilesAsync(), LoadScheduleAsync());
    }

    /// <summary>Se llama desde <c>Unloaded</c> de la página: evita fugas de la suscripción a servicios singleton.</summary>
    public void Detach()
    {
        if (!_attached) return;
        _attached = false;
        profiles.Changed -= OnProfilesChanged;
        settings.Changed -= OnSettingsChanged;
    }

    private void OnProfilesChanged(object? sender, EventArgs e) => ui.Post(() =>
    {
        if (_attached) _ = ReloadProfilesAsync();
    });

    private void OnSettingsChanged(object? sender, UserSettings s) => ui.Post(() =>
    {
        // No se pisan ediciones sin guardar del usuario.
        if (_attached && !IsScheduleDirty) ApplySchedule(s);
    });

    private async Task ReloadProfilesAsync()
    {
        var version = ++_profilesVersion;
        var (all, active) = await Background.RunAsync(async () => (await profiles.GetAllAsync(), await profiles.GetActiveAsync()));
        if (version != _profilesVersion || !_attached) return;

        Profiles.Clear();
        foreach (var p in all) Profiles.Add(new ProfileItem(p, p.Id == active.Id));
        _activeDurations = active.ToDurations();
        _activeName = ProfileNames.Display(active);
        RecalculateEstimate();
    }

    private async Task LoadScheduleAsync()
    {
        var s = await Background.RunAsync(settings.GetAsync);
        if (_attached && !IsScheduleDirty) ApplySchedule(s);
    }

    private void ApplySchedule(UserSettings s)
    {
        _loading = true;
        try
        {
            Monday = s.WorkDays.HasFlag(DayOfWeekFlags.Monday);
            Tuesday = s.WorkDays.HasFlag(DayOfWeekFlags.Tuesday);
            Wednesday = s.WorkDays.HasFlag(DayOfWeekFlags.Wednesday);
            Thursday = s.WorkDays.HasFlag(DayOfWeekFlags.Thursday);
            Friday = s.WorkDays.HasFlag(DayOfWeekFlags.Friday);
            Saturday = s.WorkDays.HasFlag(DayOfWeekFlags.Saturday);
            Sunday = s.WorkDays.HasFlag(DayOfWeekFlags.Sunday);
            EnsureTime(s.WorkStart);
            EnsureTime(s.WorkEnd);
            WorkStart = s.WorkStart;
            WorkEnd = s.WorkEnd;
            StandingGoal = s.DailyStandingGoalMinutes;
            MovementGoal = s.DailyMovementGoalMinutes;
            IsScheduleDirty = false;
        }
        finally { _loading = false; }

        RecalculateEstimate();
    }

    private void EnsureTime(TimeOnly t)
    {
        if (Times.Contains(t)) return;
        var i = 0;
        while (i < Times.Count && Times[i] < t) i++;
        Times.Insert(i, t);
    }

    private static IEnumerable<TimeOnly> BuildTimes()
    {
        for (var m = 0; m < 24 * 60; m += 15) yield return new TimeOnly(m / 60, m % 60);
    }

    // ---- Perfiles ----

    [RelayCommand]
    private void NewProfile()
    {
        ClearFeedback();
        _editId = null;
        _editItem = null;
        EditorTitle = Strings.EditorNewTitle;
        EditName = "";
        EditSitting = 60;
        EditStanding = 30;
        EditMovement = 5;
        EditMovementEnabled = true;
        IsEditing = true;
    }

    [RelayCommand]
    private void Edit(ProfileItem? item)
    {
        if (item is null || item.IsBuiltIn) return;
        ClearFeedback();
        _editId = item.Id;
        _editItem = item;
        EditorTitle = Strings.EditorEditTitle;
        // Se muestra el nombre traducido; al guardar, ProfileNames.ResolveEditedName evita persistirlo.
        EditName = item.DisplayName;
        EditSitting = item.SittingMinutes;
        EditStanding = item.StandingMinutes;
        EditMovement = item.MovementMinutes;
        EditMovementEnabled = item.MovementEnabled;
        IsEditing = true;
    }

    [RelayCommand]
    private void CancelEdit()
    {
        ClearFeedback();
        IsEditing = false;
    }

    [RelayCommand]
    private async Task SaveProfileAsync()
    {
        ClearFeedback();
        var editItem = _editItem;
        var name = editItem is null ? EditName : ProfileNames.ResolveEditedName(editItem.Name, editItem.DisplayName, EditName);
        var sitting = ToMinutes(EditSitting);
        var standing = ToMinutes(EditStanding);
        var movementEnabled = EditMovementEnabled;
        // Con Movimiento desactivado el campo puede estar vacío o fuera de rango: se envía un valor válido.
        var movement = ToMinutes(EditMovement);
        if (!movementEnabled && movement is < ProfileService.MinMinutes or > ProfileService.MaxMinutes) movement = 5;
        var id = _editId;

        await TryAsync(async () =>
        {
            await Background.RunAsync(async () =>
            {
                if (id is null)
                {
                    await profiles.CreateAsync(name, new RoutineDurations(
                        TimeSpan.FromMinutes(sitting), TimeSpan.FromMinutes(standing), TimeSpan.FromMinutes(movement), movementEnabled));
                }
                else
                {
                    await profiles.UpdateAsync(new RoutineProfile
                    {
                        Id = id.Value,
                        Name = name,
                        SittingMinutes = sitting,
                        StandingMinutes = standing,
                        MovementMinutes = movement,
                        MovementEnabled = movementEnabled,
                    });
                }
            });
            IsEditing = false;
        });
    }

    [RelayCommand]
    private Task UseAsync(ProfileItem? item) =>
        item is null ? Task.CompletedTask : RunProfileAsync(() => profiles.SetActiveAsync(item.Id));

    [RelayCommand]
    private Task DuplicateAsync(ProfileItem? item) =>
        item is null ? Task.CompletedTask : RunProfileAsync(() => profiles.DuplicateAsync(item.Id));

    [RelayCommand]
    private async Task DeleteAsync(ProfileItem? item)
    {
        if (item is null) return;
        ClearFeedback();
        var confirmed = await dialogs.ConfirmAsync(
            Strings.DeleteTitle, Strings.Format(Strings.DeleteMessageFormat, item.DisplayName), Strings.ActionDelete, Strings.ActionCancel);
        if (!confirmed) return;
        await RunProfileAsync(() => profiles.DeleteAsync(item.Id));
    }

    private async Task RunProfileAsync(Func<Task> work)
    {
        ClearFeedback();
        await TryAsync(() => Background.RunAsync(work));
    }

    // ---- Horario y objetivos ----

    private bool CanSaveSchedule() => IsScheduleDirty;

    [RelayCommand(CanExecute = nameof(CanSaveSchedule))]
    private async Task SaveScheduleAsync()
    {
        ClearFeedback();
        var version = _scheduleVersion;
        var days = CurrentDays();
        var start = WorkStart;
        var end = WorkEnd;
        var standing = ToMinutes(StandingGoal);
        var movement = ToMinutes(MovementGoal);

        await TryAsync(async () =>
        {
            await Background.RunAsync(async () =>
            {
                // Se parte de lo guardado para no pisar lo que edita la página de Configuración.
                var s = await settings.GetAsync();
                s.WorkDays = days;
                s.WorkStart = start;
                s.WorkEnd = end;
                s.DailyStandingGoalMinutes = standing;
                s.DailyMovementGoalMinutes = movement;
                await settings.SaveAsync(s);
            });
            // Si el usuario siguió editando durante el guardado, el formulario sigue modificado.
            if (version == _scheduleVersion) IsScheduleDirty = false;
            NoticeMessage = Strings.ScheduleSavedMessage;
            HasNotice = true;
        });
    }

    private DayOfWeekFlags CurrentDays()
    {
        var d = DayOfWeekFlags.None;
        if (Monday) d |= DayOfWeekFlags.Monday;
        if (Tuesday) d |= DayOfWeekFlags.Tuesday;
        if (Wednesday) d |= DayOfWeekFlags.Wednesday;
        if (Thursday) d |= DayOfWeekFlags.Thursday;
        if (Friday) d |= DayOfWeekFlags.Friday;
        if (Saturday) d |= DayOfWeekFlags.Saturday;
        if (Sunday) d |= DayOfWeekFlags.Sunday;
        return d;
    }

    // ---- Estimación ----

    private void RecalculateEstimate()
    {
        var workday = WorkEnd - WorkStart;
        if (workday <= TimeSpan.Zero)
        {
            EstimateValid = false;
            return;
        }

        RoutineDurations durations;
        if (IsEditing)
        {
            durations = new RoutineDurations(
                TimeSpan.FromMinutes(ToMinutes(EditSitting)), TimeSpan.FromMinutes(ToMinutes(EditStanding)),
                TimeSpan.FromMinutes(ToMinutes(EditMovement)), EditMovementEnabled);
            EstimateBasis = Strings.EstimateBasisEditing;
        }
        else
        {
            durations = _activeDurations;
            EstimateBasis = Strings.Format(Strings.EstimateBasisActive, _activeName);
        }

        var e = RoutineEstimator.Estimate(durations, workday, TimeSpan.FromMinutes(ToMinutes(StandingGoal)));
        EstimateWorkday = Strings.Format(Strings.EstimateWorkdayFormat, FormatDuration(workday));
        EstimateSitting = Line(e.Sitting, e.SittingPct);
        EstimateStanding = Line(e.Standing, e.StandingPct);
        EstimateMovement = durations.MovementEnabled ? Line(e.Movement, e.MovementPct) : Strings.MovementOff;
        EstimateMeetsGoal = e.MeetsStandingGoal;
        EstimateGoalText = e.MeetsStandingGoal ? Strings.EstimateMeets : Strings.EstimateNotMeets;
        EstimateValid = true;
    }

    private static string Line(TimeSpan t, double pct) =>
        Strings.Format(Strings.EstimateLineFormat, FormatDuration(t), Math.Round(pct * 100));

    private static string FormatDuration(TimeSpan t)
    {
        var total = (int)Math.Round(t.TotalMinutes);
        return total >= 60
            ? Strings.Format(Strings.DurationHoursFormat, total / 60, total % 60)
            : Strings.Format(Strings.MinutesFormat, total);
    }

    // ---- Utilidades ----

    private static int ToMinutes(double? v) => v is null ? 0 : (int)Math.Round(v.Value);

    private void ClearFeedback()
    {
        HasError = false;
        ErrorMessage = "";
        HasNotice = false;
    }

    private async Task TryAsync(Func<Task> action)
    {
        try { await action(); }
        catch (ValidationException ex)
        {
            ErrorMessage = string.Join(Environment.NewLine, ex.Errors);
            HasError = true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error en la página de Rutinas.");
            ErrorMessage = Strings.ErrorSaveFailed;
            HasError = true;
        }
    }
}
