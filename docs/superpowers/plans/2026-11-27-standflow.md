# StandFlow Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** App WPF de escritorio, personal y offline, que guía y registra la alternancia sentado / de pie / movimiento con un temporizador fiable, dashboard, rutinas, estadísticas, historial, notificaciones, bandeja, portable e instalador.

**Architecture:** Cinco proyectos (Domain → Application → Infrastructure → Desktop, + Tests). El núcleo es `TimerEngine` (Domain), una máquina de estados pura que mide tiempo activo con reloj monotónico y devuelve *efectos*; `SessionService` (Application) la orquesta, persiste los efectos, programa un único timer al próximo deadline y dispara notificaciones. La UI (WPF-UI, MVVM) solo observa `SessionService`.

**Tech Stack:** .NET 10 (SDK 10.0.400), WPF, WPF-UI 4.3.0, CommunityToolkit.Mvvm 8.4.2, EF Core Sqlite 10.0.15, LiveChartsCore.SkiaSharpView.WPF 2.2.0, H.NotifyIcon.Wpf 2.4.1, Microsoft.Extensions.Hosting 10.0.15, Serilog.Extensions.Hosting 10.0.0, Serilog.Sinks.File 7.0.0, Microsoft.Toolkit.Uwp.Notifications 7.1.3, xunit.v3 4.0.3, Inno Setup 6.

**Spec:** `docs/superpowers/specs/2026-11-27-standflow-design.md` (leerlo completo antes de cada tarea; el plan cita sus secciones como §N).

## Global Constraints

- TFM de todos los proyectos: `net10.0-windows10.0.19041.0`; Desktop además `<UseWPF>true</UseWPF>`; RID de publicación `win-x64`; `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`, versión `1.0.0` en `Directory.Build.props`.
- Versiones de paquetes fijadas en `Directory.Packages.props` (Central Package Management) con los valores del Tech Stack. EF Core se queda en 10.x.
- Sin referencias de red, sin telemetría. Ningún `HttpClient`.
- UI y textos de usuario en español; textos en `StandFlow.Desktop/Resources/Strings.resx` (y los de notificación en `StandFlow.Application/Resources/Messages.resx`).
- Nombres de actividad para mostrar: Sitting = "Sentado", Standing = "De pie", Movement = "Movimiento".
- Colores (§5): Sitting `#2F6FED`, Standing `#1E9E5A`, Movement `#F08A24`, Pausado `#8A8F98`.
- Perfil por defecto **Moderado 60/30/5**; semillas Principiante 45/10/5, Equilibrado 35/20/5, Moderado 60/30/5 (integrados, solo lectura), Personalizado 60/30/5 (editable). Rango 1–240 min.
- Defaults de UserSettings (§5): L–V, 09:00–18:00, objetivo de pie 120 min, objetivo movimiento 0, ManualConfirm, tema System, sonido on, volumen 70, recordatorio anticipado 1 min, posponer 5 min, IdleAutoPause on, umbral 5 min, PauseOnLock on, StartWithWindows on, MinimizeToTrayOnClose on, NotifyOutsideWorkHours off.
- Todos los IDs son `Guid`. Todos los instantes persistidos en UTC (`DateTimeOffset` con offset 0), guardados en SQLite como `long` (ms Unix) vía ValueConverter para que se puedan comparar en consultas.
- Datos en `%LocalAppData%\StandFlow\` (`standflow.db`, `logs\`), o `.\data\` junto al exe si existe `portable.txt`.
- Mutex `Local\StandFlow.SingleInstance`; evento `Local\StandFlow.Activate`; AUMID `StandFlow.App`; valor Run `StandFlow` = `"<exe>" --minimized`.
- `FluentWindow` con `WindowBackdropType="None"` y fondo sólido: sin Mica/Acrylic.
- Commits con trailer `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- Comando de verificación global: `dotnet build StandFlow.slnx -c Debug` y `dotnet test StandFlow.slnx` (0 errores, 0 warnings, todos los tests verdes) al cierre de cada tarea.

## Review Focus

1. **Portátil cerrado con jornada abierta que despierta después de medianoche** → la jornada se cierra en el instante de suspensión (`DayAutoEnded`); las horas dormidas no se registran ni aparece "¿Finalizar jornada?" fuera de lugar. Test en Task 5.
2. **Cambiar de perfil o de duraciones a mitad de un segmento** → el segmento actual conserva su planificado; el siguiente usa las nuevas duraciones. Test en Task 3.
3. **Pulsar un botón de un toast viejo** (de un segmento ya cerrado, p. ej. "Ya cambié" una hora después) → se ignora, no cierra el segmento actual. Test en Task 9.
4. **Doble clic rápido o comando desde bandeja + toast a la vez** → los comandos se serializan; nunca dos jornadas abiertas ni segmentos duplicados. Test en Task 9.
5. **Cambio de horario de verano / zona horaria durante la jornada** → las duraciones no cambian; la fecha de la jornada es la fecha local de inicio. Test en Task 4.

---

## Estructura de archivos

```
StandFlow/
  StandFlow.slnx  Directory.Build.props  Directory.Packages.props  .gitignore  .editorconfig
  build.ps1  installer/StandFlow.iss  tools/make-icon.ps1
  README.md  docs/INSTALL.md
  src/StandFlow.Domain/
    ActivityType.cs  Enums.cs (SegmentStatus, EndReason, PauseReason, TimerState, TransitionMode, AppTheme, NotificationKind)
    Time/IClock.cs
    Entities/RoutineProfile.cs  UserSettings.cs  WorkDay.cs  ActivitySegment.cs  PauseInterval.cs  TimerSnapshot.cs
    Timer/RoutineDurations.cs  EngineSettings.cs  ActivityCycle.cs  SegmentClosing.cs
          TimerEngine.cs  EngineEffects.cs  EngineView.cs  EngineSnapshot.cs  RecoveryPlanner.cs
    Policies/WorkSchedule.cs  WorkdayPolicy.cs  DateRangeResolver.cs  RoutineEstimator.cs
    Statistics/SegmentRecord.cs  StatisticsCalculator.cs  StatisticsResult.cs  TimelineBuilder.cs
  src/StandFlow.Application/
    Abstractions/  (repos + plataforma, ver Task 9)
    Sessions/SessionService.cs  SessionSnapshotView.cs  NotificationComposer.cs
    Profiles/ProfileService.cs   Settings/SettingsService.cs
    History/HistoryService.cs    Statistics/StatisticsService.cs   Export/CsvExporter.cs
    Monitoring/IdleMonitor.cs  WorkdayGuard.cs  SystemEventsBridge.cs
    Resources/Messages.resx
  src/StandFlow.Infrastructure/
    AppPaths.cs
    Persistence/StandFlowDbContext.cs  Configurations/*.cs  Migrations/*  DatabaseInitializer.cs  Seed.cs
    Persistence/Repositories/*.cs
    Platform/SystemClock.cs  ThreadingTimerScheduler.cs  Win32IdleDetector.cs  IdleMath.cs
             SystemEventsSource.cs  RegistryAutoStartService.cs  ToastNotificationService.cs
             ToneSynth.cs  WavSoundPlayer.cs
    DependencyInjection.cs
  src/StandFlow.Desktop/
    App.xaml(.cs)  app.manifest  Hosting/AppHost.cs  Hosting/SingleInstanceGuard.cs  Hosting/GlobalExceptionHandler.cs
    Services/ThemeService.cs  NavigationService.cs  UiDispatcher.cs
    Tray/TrayIconController.cs  TrayViewModel.cs  TrayIconFactory.cs
    Views/MainWindow.xaml  DashboardPage.xaml  RoutinesPage.xaml  StatisticsPage.xaml  HistoryPage.xaml  SettingsPage.xaml  SegmentEditDialog.xaml
    ViewModels/<Page>ViewModel.cs (uno por vista)
    Controls/CircularTimer.cs  DayTimeline.cs
    Resources/Colors.xaml  Strings.resx  Assets/standflow.ico
  tests/StandFlow.Tests/
    Fakes/FakeClock.cs  FakeScheduler.cs  FakeNotificationService.cs  FakeIdleDetector.cs  FakeSoundPlayer.cs  FakeAutoStartService.cs  TestDb.cs
    Domain/*Tests.cs  Application/*Tests.cs  Infrastructure/*Tests.cs
```

---

### Task 1: Solución y dependencias (Fase 0)

**Files:** Create `StandFlow.slnx`, `Directory.Build.props`, `Directory.Packages.props`, `.gitignore` (plantilla `dotnet new gitignore`), `.editorconfig`, los 5 `.csproj`, `tests/StandFlow.Tests/SmokeTests.cs`, `.config/dotnet-tools.json` (dotnet-ef 10.0.15).

**Interfaces:** Produces: proyectos con referencias Domain ← Application ← Infrastructure ← Desktop; Tests → Domain, Application, Infrastructure. Application tiene `InternalsVisibleTo("StandFlow.Tests")`, igual Domain e Infrastructure.

- [ ] **Step 1:** Crear solución con `dotnet new sln -n StandFlow` (genera `.slnx`), `classlib` ×3 en `src/`, `wpf` en `src/StandFlow.Desktop`, `xunit3` (o classlib + paquetes `xunit.v3`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk`) en `tests/`. Paquetes por proyecto: Domain ninguno; Application `Microsoft.Extensions.Logging.Abstractions`; Infrastructure EF Sqlite, EF Design (PrivateAssets all), `Microsoft.Toolkit.Uwp.Notifications`, `Microsoft.Win32.SystemEvents` si no viene con el TFM; Desktop WPF-UI, CommunityToolkit.Mvvm, LiveChartsCore.SkiaSharpView.WPF, H.NotifyIcon.Wpf, Hosting, Serilog.Extensions.Hosting, Serilog.Sinks.File.
- [ ] **Step 2:** Test `SmokeTests.Solution_builds` = `Assert.True(true)` solo para validar el runner.
- [ ] **Step 3:** Run `dotnet build StandFlow.slnx` y `dotnet test StandFlow.slnx`. Expected: 0 warnings, 1 test passed. Si LiveCharts 2.2.0 o WPF-UI 4.3.0 no restauran/compilan con net10.0-windows: bajar LiveCharts a 2.0.5; registrar el cambio en README "Dependencias".
- [ ] **Step 4:** `dotnet tool restore` funciona (`dotnet ef --version` → 10.0.15).
- [ ] **Step 5:** Commit `chore: solución y dependencias de StandFlow`.

---

### Task 2: Dominio base (entidades, ciclo, regla de cierre, reloj)

**Files:** Create los archivos de `src/StandFlow.Domain/` hasta `Timer/SegmentClosing.cs`; `tests/.../Fakes/FakeClock.cs`; Test `tests/.../Domain/ActivityCycleTests.cs`, `SegmentClosingTests.cs`.

**Interfaces — Produces:**
- `enum ActivityType { Sitting, Standing, Movement }`; `enum SegmentStatus { InProgress, Completed, EndedEarly, Skipped, Interrupted }`; `enum EndReason { PlannedTransition, AutoTransition, Skip, ManualSwitch, Reset, DayEnded, DayAutoEnded, RecoveredAfterCrash }`; `enum PauseReason { Manual, Idle, Lock, Suspend, AppClosed, Recovery }`; `enum TimerState { Idle, Running, Paused, AwaitingConfirmation }`; `enum TransitionMode { ManualConfirm, Auto }`; `enum AppTheme { System, Light, Dark }`; `enum NotificationKind { EarlyReminder, TransitionDue, TransitionReminder }`.
- `interface IClock { DateTimeOffset UtcNow { get; } long MonotonicTimestamp { get; } TimeSpan Between(long from, long to); TimeZoneInfo LocalZone { get; } }`
- Entidades (clases mutables con `{ get; set; }` para EF): campos exactos de §5. Además `ActivitySegment.Pauses : List<PauseInterval>`, `PauseInterval.Id : Guid`, `TimerSnapshot { int Id = 1; string EngineJson; DateTimeOffset LastCheckpointUtc; bool ExitedCleanly; DateTimeOffset? ExitedAtUtc }`, `UserSettings.WorkDays : DayOfWeekFlags` (`[Flags] enum DayOfWeekFlags { Monday=1 … Sunday=64 }`), `RoutineProfile.ToDurations()`.
- `record RoutineDurations(TimeSpan Sitting, TimeSpan Standing, TimeSpan Movement, bool MovementEnabled) { TimeSpan For(ActivityType t); static RoutineDurations Moderate }`
- `static class ActivityCycle { ActivityType Next(ActivityType current, bool movementEnabled) }`
- `static class SegmentClosing { SegmentStatus? Resolve(EndReason reason, TimeSpan active, TimeSpan planned) }` — `null` = descartar.
- `FakeClock(DateTimeOffset startUtc, TimeZoneInfo zone)`: `Advance(TimeSpan)` (pared + monotónico), `JumpWall(TimeSpan)` (solo pared), `Sleep(TimeSpan, bool monotonicIncludesSleep)`. Monotónico en ticks de 100 ns.
- Zona de pruebas: `TestZones.Minus3 = TimeZoneInfo.CreateCustomTimeZone("T-03", TimeSpan.FromHours(-3), "T-03", "T-03")`.

- [ ] **Step 1: Tests**
```csharp
[Theory] // ActivityCycleTests
[InlineData(Sitting, true, Standing)] [InlineData(Standing, true, Movement)] [InlineData(Movement, true, Sitting)]
[InlineData(Standing, false, Sitting)] [InlineData(Sitting, false, Standing)]
void Next_follows_cycle(ActivityType cur, bool mov, ActivityType expected) => Assert.Equal(expected, ActivityCycle.Next(cur, mov));

// SegmentClosingTests  (planned = 30 min)
Resolve(Skip, 31m) == Completed;  Resolve(ManualSwitch, 30m) == Completed;  Resolve(DayEnded, 45m) == Completed
Resolve(Skip, 10m) == Skipped;    Resolve(Skip, 20s) == Skipped
Resolve(ManualSwitch, 10m) == EndedEarly;  Resolve(Reset, 10m) == EndedEarly;  Resolve(DayEnded, 10m) == EndedEarly;  Resolve(DayAutoEnded, 10m) == EndedEarly
Resolve(ManualSwitch, 29s) == null;  Resolve(Reset, 29s) == null
Resolve(RecoveredAfterCrash, 10m) == Interrupted
Resolve(PlannedTransition, 30m) == Completed;  Resolve(AutoTransition, 30m) == Completed
```
- [ ] **Step 2:** Run `dotnet test --filter "FullyQualifiedName~ActivityCycle|FullyQualifiedName~SegmentClosing"` → FAIL (no compila).
- [ ] **Step 3:** Implementar. Orden de `SegmentClosing.Resolve`: `RecoveredAfterCrash`→Interrupted; active ≥ planned→Completed; Skip→Skipped; (ManualSwitch|Reset) y active < 30 s→null; resto→EndedEarly.
- [ ] **Step 4:** Tests PASS.
- [ ] **Step 5:** Commit `feat(domain): entidades, ciclo de actividades y regla de cierre`.

---

### Task 3: TimerEngine — ciclo, transiciones y comandos

**Files:** Create `Timer/TimerEngine.cs`, `EngineEffects.cs`, `EngineView.cs`, `EngineSettings.cs`; Test `Domain/TimerEngineTransitionTests.cs`.

**Interfaces — Produces:**
```csharp
record EngineSettings(TransitionMode Mode, TimeSpan EarlyReminder, bool PauseOnLock, bool IdleAutoPause);
abstract record EngineEffect;
record DayStarted(WorkDay Day) : EngineEffect;
record SegmentStarted(ActivitySegment Segment) : EngineEffect;
record SegmentClosed(ActivitySegment Segment) : EngineEffect;      // Status, EndReason, EndUtc, ActualSeconds, PausedSeconds, Pauses finales
record SegmentDiscarded(Guid SegmentId) : EngineEffect;
record PauseClosed(Guid SegmentId, PauseInterval Pause) : EngineEffect;
record DayEnded(Guid WorkDayId, DateTimeOffset EndUtc, EndReason Reason) : EngineEffect;
record NotificationDue(NotificationKind Kind, Guid SegmentId, ActivityType Current, ActivityType Next) : EngineEffect;
record StateChanged : EngineEffect;
record EngineView(TimerState State, ActivityType? Current, ActivityType? Next, PauseReason? PauseReason,
    TimeSpan Active, TimeSpan Planned, TimeSpan Remaining /*≥0*/, TimeSpan Overtime /*≥0*/,
    Guid? WorkDayId, Guid? SegmentId, DateTimeOffset? SegmentStartUtc, DateOnly? WorkDayDate, ActivityType? StateBeforePause);

sealed class TimerEngine {
  TimerEngine(IClock clock, EngineSettings settings, RoutineDurations durations);
  EngineView View { get; }
  IReadOnlyList<EngineEffect> StartDay(ActivityType initial);
  IReadOnlyList<EngineEffect> Confirm();
  IReadOnlyList<EngineEffect> Snooze(TimeSpan duration);
  IReadOnlyList<EngineEffect> Extend(TimeSpan amount);
  IReadOnlyList<EngineEffect> Skip();
  IReadOnlyList<EngineEffect> SwitchTo(ActivityType type);
  IReadOnlyList<EngineEffect> Reset();
  IReadOnlyList<EngineEffect> EndDay();
  IReadOnlyList<EngineEffect> Tick();                      // evalúa deadlines (y en Task 4, huecos de sueño)
  DateTimeOffset? NextDeadlineUtc();                       // próximo instante relevante en pared, o null
  void UpdateDurations(RoutineDurations d);                // aplica desde el próximo segmento
  void UpdateSettings(EngineSettings s);
}
```
Reglas: comandos inválidos para el estado actual devuelven lista vacía (no lanzan). Toda lista con cambios incluye `StateChanged` al final. `WorkDay.LocalDate` = fecha local (clock.LocalZone) de `StartedUtc`. Instantes de pared de un segmento derivados: `EndUtc = StartUtc + Active + Paused` (nunca `clock.UtcNow`). En modo Auto el segmento se cierra con Active = Planned exacto y el excedente pasa al nuevo segmento (cuyo StartUtc = StartUtc anterior + Planned + Paused anterior). Early reminder solo si `EarlyReminder > 0` y planned > EarlyReminder, una vez por segmento; `TransitionDue` una vez por segmento; `TransitionReminder` una vez por snooze.

- [ ] **Step 1: Tests** (clock `FakeClock(2026-11-30T12:00Z, Minus3)`, settings Manual/1 min/true/true, durations Moderate):
```csharp
StartDay_opens_day_and_sitting_segment: fx has DayStarted(LocalDate 2026-11-30), SegmentStarted(Sitting, PlannedSeconds 3600); View.State Running; View.Next Standing
Commands_in_Idle_are_noops: new engine; Assert.Empty(e.Confirm()); Empty(Skip()); Empty(Tick())
Tick_at_59m_emits_EarlyReminder_once: Advance 59m; Tick → NotificationDue(EarlyReminder, Sitting→Standing); Tick again → no NotificationDue
Tick_at_60m_manual_enters_Awaiting: Advance 60m; Tick → State AwaitingConfirmation, NotificationDue(TransitionDue); second Tick → none
Overtime_counts_as_current_activity: Advance 60m, Tick, Advance 7m; View.Overtime == 7m; Confirm → SegmentClosed(Sitting, ActualSeconds 4020, Completed, PlannedTransition), SegmentStarted(Standing, 1800)
Auto_mode_closes_at_exact_planned: Mode Auto; Advance 60m+2s; Tick → SegmentClosed(ActualSeconds 3600, Completed, AutoTransition, EndUtc 13:00Z); View.Current Standing, View.Active 2s
Full_cycle_order: Auto; Advance 60m Tick, 30m Tick, 5m Tick → started types Standing, Movement, Sitting
Movement_disabled_cycle: durations MovementEnabled=false; Standing → next Sitting
Skip_before_planned_is_Skipped: Advance 10m; Skip → Closed(Skipped, Skip, 600); Started(Standing)
Skip_while_awaiting_is_Completed: Advance 61m, Tick, Skip → Closed(Completed, Skip)
SwitchTo_sets_cycle: Advance 10m; SwitchTo(Standing) → Closed(EndedEarly, ManualSwitch); View.Next == Movement
SwitchTo_under_30s_discards: Advance 20s; SwitchTo(Movement) → SegmentDiscarded; no SegmentClosed
Reset_restarts_same_type: Advance 10m; Reset → Closed(EndedEarly, Reset, 600); Started(Sitting, 3600); View.Active 0
Extend_running: Advance 10m; Extend(5m) → Planned 3900; Advance 50m Tick → still Running; Advance 5m Tick → Awaiting
Extend_awaiting_counts_from_now: Advance 68m (Tick at 60m) ; Extend(5m) → State Running, Planned 4380
Snooze_reminds_once: Advance 60m Tick; Snooze(5m); Advance 3m Tick → no notification; Advance 2m Tick → NotificationDue(TransitionReminder); Advance 5m Tick → none; State still Awaiting
EndDay_closes_everything: Advance 70m (Tick at 60) ; EndDay → Closed(Completed, DayEnded), DayEnded(DayEnded); View.State Idle
NextDeadline_points_to_early_reminder_then_planned: Advance 10m → NextDeadlineUtc == 12:59Z; Advance 49m Tick → 13:00Z
UpdateDurations_applies_next_segment  [Review Focus 2]: Advance 10m; UpdateDurations(Sitting 45, Standing 10, …); View.Planned == 60m; Advance 50m Tick, Confirm → Started(Standing, 600)
```
- [ ] **Step 2:** Run `dotnet test --filter FullyQualifiedName~TimerEngineTransition` → FAIL.
- [ ] **Step 3:** Implementar. Estado interno: day, segmento actual (StartUtc, Planned, activeAtResume, monoAtResume, pausedTotal, pauses), nextType, flags `earlyNotified`, `dueNotified`, `snoozeUntilUtc?`. `Active` = activeAtResume + clock.Between(monoAtResume, now) si corre.
- [ ] **Step 4:** PASS.
- [ ] **Step 5:** Commit `feat(domain): máquina de estados del temporizador`.

---

### Task 4: TimerEngine — pausas, inactividad, bloqueo, suspensión y reloj

**Files:** Modify `TimerEngine.cs`; Test `Domain/TimerEnginePauseTests.cs`.

**Interfaces — Produces:**
```csharp
IReadOnlyList<EngineEffect> Pause(PauseReason reason, DateTimeOffset? startedAtUtc = null); // startedAt solo para Idle (retroactivo)
IReadOnlyList<EngineEffect> Resume(PauseReason? clearing = null);  // null = manual: limpia cualquier pausa; no-null: solo si la pausa abierta tiene esa razón
IReadOnlyList<EngineEffect> NotifyClockChanged();                  // re-ancla pared↔monotónico
```
Reglas (§6): Pausa en Running o Awaiting; al reanudar vuelve al estado previo. Idle y Lock se ignoran si Current == Movement o si la opción correspondiente está desactivada. Duración de una pausa = diferencia de **pared** (clamp ≥ 0); tiempo activo = **monotónico**. Retroactivo: `Active -= (now − startedAt)` acotado a [0, Active]. `Tick()` detecta sueño sin evento (SessionService garantiza un Tick cada ≤ 60 s mientras hay jornada): (a) si desde el último Tick el monotónico avanzó > 120 s, todo ese intervalo se trata como pausa `Suspend` cerrada (Active queda en el valor del último Tick); (b) si no, pero la pared avanzó > 60 s más que el monotónico, se agrega una pausa `Suspend` cerrada por esa diferencia (Active no cambia). Un `NotifyClockChanged()` previo desactiva (b) para ese intervalo.

- [ ] **Step 1: Tests**
```csharp
Manual_pause_excludes_time: Advance 10m; Pause(Manual); Advance 20m; Resume() → PauseClosed(Duration 20m, Manual); View.Active 10m; Advance 50m Tick → Awaiting
Auto_resume_cannot_clear_manual: Pause(Manual); Resume(PauseReason.Lock) → empty; State Paused
Lock_pauses_and_unlock_resumes: Pause(Lock); Advance 5m; Resume(Lock) → Running, Active unchanged
Lock_ignored_when_option_off: PauseOnLock=false; Pause(Lock) → empty
Idle_is_retroactive: Advance 20m; Pause(Idle, now−5m) → View.Active 15m; on Resume(Idle) after 3m PauseClosed.StartUtc == 12:15Z, Duration 8m
Movement_ignores_idle_and_lock_but_not_suspend: SwitchTo(Movement) after 1m; Pause(Idle,…) empty; Pause(Lock) empty; Pause(Suspend) → Paused
Pause_in_awaiting_returns_to_awaiting: Advance 60m Tick; Pause(Idle, now); Resume(Idle) → State AwaitingConfirmation
Suspend_with_event: Advance 10m; Pause(Suspend); clock.Sleep(2h, monotonicIncludesSleep:false); Resume(Suspend) → Active 10m, PauseClosed 2h Suspend
Sleep_without_event_monotonic_included: Advance 10m Tick; clock.Sleep(2h, true); Tick → Active 10m, PauseClosed(Suspend) ≈ 2h (±60s)
Sleep_without_event_monotonic_excluded: Advance 10m Tick; clock.Sleep(2h, false); Tick → Active 10m, PauseClosed(Suspend) 2h
Wall_jump_forward_does_not_change_duration: Advance 10m; JumpWall(+1h); NotifyClockChanged(); Advance 10m; SwitchTo(Standing) → Closed ActualSeconds 1200, EndUtc == StartUtc+20m
Wall_jump_backward_does_not_change_duration: idem con JumpWall(−1h)
Dst_or_zone_change_keeps_workday_date  [Review Focus 5]: StartDay 2026-11-30T12:00Z (09:00 local); JumpWall(+1h)+NotifyClockChanged; Advance 2h; View.WorkDayDate == 2026-11-30; EndDay → durations sum 7200 s
```
- [ ] **Step 2:** FAIL. - [ ] **Step 3:** Implementar. - [ ] **Step 4:** PASS (incluye Task 3).
- [ ] **Step 5:** Commit `feat(domain): pausas, suspensión y robustez ante cambios de reloj`.

---

### Task 5: Snapshot, salida voluntaria, recuperación y fin automático

**Files:** Create `Timer/EngineSnapshot.cs`, `Timer/RecoveryPlanner.cs`; Modify `TimerEngine.cs`; Test `Domain/TimerEngineRecoveryTests.cs`.

**Interfaces — Produces:**
```csharp
record EngineSnapshot(...);   // todo el estado interno serializable con System.Text.Json; Active guardado como TimeSpan (no ticks monotónicos)
EngineSnapshot TimerEngine.ToSnapshot();
IReadOnlyList<EngineEffect> AppExit();                          // Pause(AppClosed)
IReadOnlyList<EngineEffect> AutoEnd(DateTimeOffset atUtc);      // cierra segmento y día en atUtc (≤ ahora), razón DayAutoEnded
static (TimerEngine Engine, IReadOnlyList<EngineEffect> Effects, RecoveryOutcome Outcome)
  TimerEngine.Restore(EngineSnapshot snap, bool exitedCleanly, DateTimeOffset lastCheckpointUtc, DateTimeOffset? exitedAtUtc,
                      IClock clock, EngineSettings s, RoutineDurations d);
enum RecoveryOutcome { NothingToRestore, Resumed, ClosedAfterCrash, ClosedDayAfterExit }
```
Reglas (§6 "Salir y volver" y "Recuperación"):
- Salida limpia, misma fecha local → retoma; pausa `AppClosed` desde exitedAt hasta ahora; vuelve a Running o Awaiting (si Active ≥ Planned).
- Salida limpia, otra fecha → cierra segmento y día en exitedAt (`DayEnded`) → `ClosedDayAfterExit`.
- Crash, misma fecha y now − checkpoint < 15 min → retoma con pausa `Recovery` desde checkpoint; si estaba Paused queda Paused.
- Crash, otro caso → segmento `Interrupted/RecoveredAfterCrash` en checkpoint y día cerrado (`DayEnded` con razón RecoveredAfterCrash) → `ClosedAfterCrash`.
- `AutoEnd(t)`: si corría, Active −= (now − t); pausa abierta que empezó antes de t se cierra en t; las que empiezan después de t se descartan.
- Resume(Suspend) cuando la fecha local de ahora ≠ fecha local del inicio de la pausa → en lugar de reanudar, `AutoEnd(inicio de la pausa)`.

- [ ] **Step 1: Tests**
```csharp
Snapshot_roundtrip_json: Advance 10m; Pause(Manual); json = JsonSerializer.Serialize(ToSnapshot()); Restore(Deserialize(json), exitedCleanly:false, checkpoint:now) → View equal (State Paused, Active 10m)
Exit_and_return_same_day_resumes: Advance 10m; AppExit(); exitedAt=now; Advance 1h; Restore(clean) → Resumed, Running, Active 10m; effects include PauseClosed(AppClosed, 1h)
Exit_after_planned_returns_awaiting: Advance 65m (Tick at 60); AppExit; Advance 30m; Restore(clean) → State AwaitingConfirmation
Exit_and_return_next_day_closes_at_exit: Advance 10m; AppExit; clock to 2026-12-01T12:00Z; Restore(clean) → ClosedDayAfterExit; SegmentClosed.EndUtc == 12:10Z (+ pausa 0), DayEnded.EndUtc == 12:10Z, State Idle
Crash_under_15m_resumes_with_recovery_pause: Advance 10m; checkpoint=now; Advance 12m; Restore(crash) → Resumed; PauseClosed(Recovery, 12m)
Crash_over_15m_closes_interrupted: checkpoint at 10m; Advance 20m; Restore(crash) → ClosedAfterCrash; Closed(Interrupted, RecoveredAfterCrash, ActualSeconds 600)
AutoEnd_in_the_past_trims_active: Advance 40m; AutoEnd(12:25Z) → Closed(ActualSeconds 1500, DayAutoEnded), DayEnded(12:25Z, DayAutoEnded), State Idle
AutoEnd_closes_open_pause_at_t: Advance 20m; Pause(Idle, now); Advance 30m; AutoEnd(12:30Z) → pause Duration 10m, ActualSeconds 1200
Suspend_across_midnight_autoends  [Review Focus 1]: clock 2026-12-01T02:00Z (=23:00 local 11-30); StartDay; Advance 30m; Pause(Suspend); Sleep(9h,false); Resume(Suspend) → DayEnded(02:30Z, DayAutoEnded), Closed ActualSeconds 1800, State Idle
```
- [ ] **Step 2:** FAIL. - [ ] **Step 3:** Implementar. - [ ] **Step 4:** PASS.
- [ ] **Step 5:** Commit `feat(domain): snapshot, salida/recuperación y fin automático`.

---

### Task 6: Políticas puras: horario, rangos y estimación

**Files:** Create `Policies/WorkSchedule.cs`, `WorkdayPolicy.cs`, `DateRangeResolver.cs`, `RoutineEstimator.cs`; Tests `Domain/WorkdayPolicyTests.cs`, `DateRangeResolverTests.cs`, `RoutineEstimatorTests.cs`.

**Interfaces — Produces:**
```csharp
record WorkSchedule(DayOfWeekFlags Days, TimeOnly Start, TimeOnly End) { bool IsWorkDay(DateOnly d); }
record WorkdayContext(DateTimeOffset NowUtc, TimeZoneInfo Zone, WorkSchedule Schedule, TimeSpan IdleThreshold,
    DateOnly? OpenDayDate, DateTimeOffset? LastInputUtc, bool KeepWorkingChosen, bool EndPromptShown, DateOnly? StartPromptShownFor);
record WorkdayDecision(bool ShowStartPrompt, bool ShowEndPrompt, DateTimeOffset? AutoEndAtUtc);
static class WorkdayPolicy { WorkdayDecision Evaluate(WorkdayContext c); DateTimeOffset NextCheckUtc(WorkdayContext c); }
enum StatsPeriod { Today, Yesterday, ThisWeek, PreviousWeek, ThisMonth, PreviousMonth, Custom }
static class DateRangeResolver { (DateOnly From, DateOnly To) Resolve(StatsPeriod p, DateOnly today, DateOnly? from = null, DateOnly? to = null); }
record RoutineEstimate(TimeSpan Sitting, TimeSpan Standing, TimeSpan Movement, double SittingPct, double StandingPct, double MovementPct, bool MeetsStandingGoal);
static class RoutineEstimator { RoutineEstimate Estimate(RoutineDurations d, TimeSpan workday, TimeSpan standingGoal); }
```
Reglas WorkdayPolicy (§6 fin automático, §9 inicio): Start prompt si día laboral, sin jornada abierta, ahora local ∈ [Start, End) y StartPromptShownFor ≠ hoy. End prompt si jornada abierta, día de la jornada = hoy, ahora ≥ End y !EndPromptShown. AutoEnd: (a) jornada abierta con OpenDayDate < hoy local → `lastInput < medianoche − IdleThreshold ? lastInput : medianoche − 1 s` (medianoche = inicio del día siguiente a OpenDayDate, en UTC); (b) mismo día, EndPromptShown, !KeepWorkingChosen, ahora ≥ End y ahora − lastInput ≥ 30 min → lastInput. `NextCheckUtc` = el menor entre próximo Start, próximo End, próxima medianoche, y ahora+1 min si hay espera de 30 min en curso.
Estimador: ciclo completo repetido; el resto se llena en orden del ciclo.

- [ ] **Step 1: Tests** (zona Minus3, horario L–V 09:00–18:00, umbral 5 m)
```csharp
Start_prompt_at_start_time: lunes 2026-11-30 09:00 local, sin jornada → ShowStartPrompt
Start_prompt_when_app_starts_late: 09:20 → true;  18:30 → false;  sábado 2026-11-28 10:00 → false;  StartPromptShownFor = hoy → false
End_prompt_at_end_time: jornada 11-30 abierta, 18:00 → ShowEndPrompt
Autoend_after_30m_idle: 18:40, lastInput 18:05, EndPromptShown → AutoEndAtUtc == 18:05 local
No_autoend_when_keep_working: idem KeepWorkingChosen → AutoEndAtUtc null
No_autoend_if_active: 18:40, lastInput 18:35 → null
Midnight_idle_ends_at_last_input: OpenDayDate 11-30, ahora 12-01 00:00:05, lastInput 23:10 → 23:10
Midnight_active_ends_at_235959: lastInput 23:58 → 2026-11-30 23:59:59 local
Ranges (today = jueves 2026-11-26): Today 26..26; Yesterday 25..25; ThisWeek 23..26; PreviousWeek 16..22; ThisMonth 11-01..11-26; PreviousMonth 10-01..10-31; Custom(10-05,10-09) → igual; Custom con from>to → ArgumentException
Estimate_moderate_9h: Estimate(Moderate, 9h, 120m) → Sitting 360m, Standing 155m, Movement 25m, MeetsStandingGoal true
Estimate_beginner_8h: Principiante 45/10/5, 8h → Sitting 360m, Standing 80m, Movement 40m; goal 120 → false
```
- [ ] **Step 2:** FAIL. - [ ] **Step 3:** Implementar. - [ ] **Step 4:** PASS.
- [ ] **Step 5:** Commit `feat(domain): políticas de horario, rangos y estimación`.

---

### Task 7: Cálculo de estadísticas y línea temporal

**Files:** Create `Statistics/SegmentRecord.cs`, `StatisticsResult.cs`, `StatisticsCalculator.cs`, `TimelineBuilder.cs`; Tests `Domain/StatisticsCalculatorTests.cs`, `TimelineBuilderTests.cs`.

**Interfaces — Produces:**
```csharp
record PauseSpan(DateTimeOffset StartUtc, DateTimeOffset EndUtc, PauseReason Reason);
record SegmentRecord(Guid Id, ActivityType Type, DateTimeOffset StartUtc, DateTimeOffset EndUtc, int PlannedSeconds,
    int ActualSeconds, int PausedSeconds, SegmentStatus Status, EndReason? EndReason, bool IsManuallyEdited, IReadOnlyList<PauseSpan> Pauses);
record DayStats(DateOnly Date, TimeSpan Sitting, TimeSpan Standing, TimeSpan Movement, bool StandingGoalMet);
record StatisticsResult(DateOnly From, DateOnly To, TimeSpan TotalSitting, TimeSpan TotalStanding, TimeSpan TotalMovement,
    TimeSpan AvgSitting, TimeSpan AvgStanding, TimeSpan AvgMovement, int DaysWithActivity, int GoalsMet,
    int Completed, int Skipped, int EndedEarly, double CompliancePercent, IReadOnlyList<DayStats> Days);
static class StatisticsCalculator { StatisticsResult Compute(IReadOnlyList<SegmentRecord> segs, DateOnly from, DateOnly to, TimeZoneInfo zone, TimeSpan standingGoal); }
record TimelineBlock(double StartFraction, double WidthFraction, ActivityType? Type /* null = pausa */);
static class TimelineBuilder { IReadOnlyList<TimelineBlock> Build(IReadOnlyList<SegmentRecord> segs, DateTimeOffset windowStartUtc, DateTimeOffset windowEndUtc); }
```
Reglas: tiempo activo de un segmento = [Start, End] menos sus pausas, recortado a cada día local; si `Pauses` no cuadra (datos legados), escalar a `ActualSeconds`. `Days` incluye todos los días del rango (0 si vacío). Promedios sobre `DaysWithActivity` (0 si no hay). Conteos solo de segmentos con fecha local de inicio en el rango y Status ≠ InProgress. Cumplimiento = Completed / (Completed + Skipped + EndedEarly) × 100, excluyendo EndReason ∈ {Reset, DayEnded, DayAutoEnded, RecoveredAfterCrash}; 0 si el denominador es 0. Ventana de timeline del día = min(WorkStart, primer segmento) .. max(WorkEnd, ahora).

- [ ] **Step 1: Tests**
```csharp
Segment_crossing_midnight_is_split: Standing 23:30–00:30 local sin pausas, rango 11-30..12-01 → Days[0].Standing 30m, Days[1].Standing 30m
Pauses_excluded: Sitting 10:00–11:00 con pausa 10:20–10:40 → TotalSitting 40m
Goal_met_per_day: dos segmentos de pie de 60m el 11-30, goal 120m → GoalsMet 1, Days[0].StandingGoalMet
Compliance_excludes_reset_and_day_end: 3 Completed, 1 Skipped, 1 EndedEarly(Reset), 1 EndedEarly(DayEnded) → Compliance 75.0
Empty_range_no_division_by_zero: [] → Totals 0, Compliance 0, Avg 0, Days.Count == rango
Averages_over_active_days_only: rango 7 días, actividad 2 días con 60m sentado c/u → AvgSitting 60m
InProgress_counts_time_not_sessions: segmento InProgress de 20m → TotalSitting 20m, Completed 0
Timeline_blocks: ventana 09:00–18:00, Sitting 09:00–10:00 con pausa 09:30–09:45 → bloques [0,0.0556 Sitting],[0.0556,0.0278 null],[0.0833,0.0278 Sitting] (±0.001)
```
- [ ] **Step 2–4:** FAIL → implementar → PASS.
- [ ] **Step 5:** Commit `feat(domain): estadísticas y línea temporal`.

---

### Task 8: Persistencia (EF Core + SQLite)

**Files:** Create `Infrastructure/AppPaths.cs`, `Persistence/*`, `Persistence/Repositories/*`, migración `InitialCreate`; Create en Application `Abstractions/IProfileRepository.cs`, `ISettingsRepository.cs`, `IActivityRepository.cs`, `ISnapshotRepository.cs`; Tests `Infrastructure/AppPathsTests.cs`, `PersistenceTests.cs`, `Fakes/TestDb.cs`.

**Interfaces — Produces:**
```csharp
record AppPaths(string DataDirectory, string DatabasePath, string LogsDirectory, bool IsPortable) {
  static AppPaths Resolve(string exeDirectory, string localAppData); }       // portable si existe exeDirectory/portable.txt → exeDirectory/data
interface IProfileRepository { Task<IReadOnlyList<RoutineProfile>> GetAllAsync(CancellationToken ct=default); Task<RoutineProfile?> GetAsync(Guid id, ...);
  Task AddAsync(RoutineProfile p, ...); Task UpdateAsync(RoutineProfile p, ...); Task DeleteAsync(Guid id, ...); }
interface ISettingsRepository { Task<UserSettings> GetAsync(...); Task SaveAsync(UserSettings s, ...); }
interface IActivityRepository {
  Task AddWorkDayAsync(WorkDay d, ...); Task UpdateWorkDayAsync(WorkDay d, ...);
  Task UpsertSegmentAsync(ActivitySegment s, ...);            // inserta/actualiza segmento y sus pausas (reemplaza la colección)
  Task DeleteSegmentAsync(Guid id, ...);
  Task<ActivitySegment?> GetSegmentAsync(Guid id, ...);
  Task<IReadOnlyList<ActivitySegment>> GetSegmentsOverlappingAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, ...);  // incluye Pauses
  Task<bool> OverlapsAsync(DateTimeOffset startUtc, DateTimeOffset endUtc, Guid excludeId, ...); }
interface ISnapshotRepository { Task<TimerSnapshot?> LoadAsync(...); Task SaveAsync(TimerSnapshot s, ...); }
static class DatabaseInitializer { Task InitializeAsync(StandFlowDbContext db, AppPaths paths, ILogger log, CancellationToken ct=default); }
static class DependencyInjection { IServiceCollection AddStandFlowInfrastructure(this IServiceCollection s, AppPaths paths); }
static class Seed { Guid BeginnerId, BalancedId, ModerateId, CustomId; }  // GUIDs fijos
```
DbContext: `IDbContextFactory<StandFlowDbContext>` (repos crean contexto por operación; seguros desde varios hilos). Converter `DateTimeOffset ↔ long` (ms Unix UTC) en todas las propiedades DateTimeOffset; `ProfileSnapshot` como TEXT JSON; `PRAGMA journal_mode=WAL` al abrir; cascada Segment→Pauses; índice en `ActivitySegment.StartUtc`. Semillas con `HasData` (4 perfiles + UserSettings Id=1 con defaults de Global Constraints). Backup: si existe el archivo y `GetPendingMigrations()` no está vacío, copiar a `standflow.db.bak-<yyyyMMddHHmmss>` antes de `MigrateAsync`, conservando los 3 más recientes.

- [ ] **Step 1: Tests** (`TestDb` = SQLite `:memory:` con conexión abierta compartida + factory)
```csharp
AppPaths_default: Resolve(@"C:\x", @"C:\L") → DataDirectory C:\L\StandFlow, IsPortable false
AppPaths_portable: tmp dir con portable.txt → DataDirectory <tmp>\data, IsPortable true
Migrate_seeds_profiles_and_settings: 4 perfiles; Moderado 60/30/5 IsBuiltIn; Personalizado !IsBuiltIn; settings.ActiveProfileId == Seed.ModerateId, DailyStandingGoalMinutes 120
Segment_roundtrip_with_pauses: Upsert segmento con 2 pausas; Get → 2 pausas, instantes iguales al ms
Upsert_replaces_pauses: Upsert con 2 pausas, luego con 1 → 1
Overlapping_query_includes_crossing: seg 23:30–00:30; Get(00:00..01:00) → contiene
Overlaps_detects_and_excludes_self
Delete_cascades_pauses
No_backup_when_up_to_date: archivo temporal; InitializeAsync dos veces → ningún *.bak-*
Backup_created_before_pending_migration: archivo temporal SQLite existente con solo una tabla `Dummy` (sin __EFMigrationsHistory) → InitializeAsync crea exactamente 1 *.bak-* y luego migra
Backups_keep_three_most_recent: 4 backups previos fabricados + 1 nuevo → quedan 3
```
- [ ] **Step 2:** FAIL. - [ ] **Step 3:** Implementar; generar migración con `dotnet ef migrations add InitialCreate -p src/StandFlow.Infrastructure -s src/StandFlow.Infrastructure` usando un `IDesignTimeDbContextFactory`. - [ ] **Step 4:** PASS.
- [ ] **Step 5:** Commit `feat(infra): persistencia SQLite con migraciones y semillas`.

---

### Task 9: SessionService (orquestador)

**Files:** Create `Application/Abstractions/ITimerScheduler.cs`, `INotificationService.cs`, `ISoundPlayer.cs`; `Sessions/SessionService.cs`, `SessionSnapshotView.cs`, `NotificationComposer.cs`, `Resources/Messages.resx`; Fakes en tests; Test `Application/SessionServiceTests.cs`, `NotificationComposerTests.cs`.

**Interfaces — Consumes:** Task 3–8. **Produces:**
```csharp
interface ITimerScheduler { IDisposable Schedule(TimeSpan due, Func<Task> callback); }
enum NotificationAction { Confirm, Snooze, Extend5, StartDay, EndDay, KeepWorking, Open }
record NotificationButton(string Label, NotificationAction Action);
enum NotificationCategory { Transition, EarlyReminder, Goal, StartPrompt, EndPrompt }
record NotificationRequest(NotificationCategory Category, string Title, string Body, string Tag, Guid? SegmentId, IReadOnlyList<NotificationButton> Buttons, SoundCue Sound);
record NotificationActivation(NotificationAction Action, Guid? SegmentId);
interface INotificationService { void Show(NotificationRequest r); void Remove(string tag); event EventHandler<NotificationActivation>? Activated; }
enum SoundCue { Transition, Reminder, Goal }
interface ISoundPlayer { void Play(SoundCue cue, int volume); }
record SessionSnapshotView(EngineView Engine, TimeSpan TodaySitting, TimeSpan TodayStanding, TimeSpan TodayMovement, TimeSpan StandingGoal,
    IReadOnlyList<SegmentRecord> TodaySegments, bool EndPromptActive, RecoveryOutcome? LastRecovery);
sealed class SessionService : IAsyncDisposable {
  event EventHandler? Changed;                  // se dispara fuera del hilo de UI
  SessionSnapshotView Current { get; }
  Task InitializeAsync(CancellationToken ct = default);   // carga settings/perfil, Restore, aplica efectos, programa
  Task StartDayAsync(ActivityType initial); Task PauseAsync(); Task ResumeAsync(); Task ConfirmAsync(); Task SnoozeAsync();
  Task ExtendAsync(int minutes); Task SkipAsync(); Task SwitchToAsync(ActivityType t); Task ResetAsync(); Task EndDayAsync();
  Task KeepWorkingAsync();
  Task AutoPauseAsync(PauseReason r, DateTimeOffset? since = null); Task AutoResumeAsync(PauseReason r);
  Task AutoEndAsync(DateTimeOffset atUtc); Task ClockChangedAsync(); Task ExitAsync();
  Task HandleActivationAsync(NotificationActivation a);   // ignora si a.SegmentId != segmento actual (salvo StartDay/EndDay/KeepWorking/Open)
  Task ApplySettingsAsync(UserSettings s, RoutineDurations d);
  Task RefreshTodayAsync();                              // recalcula totales del día (tras editar/borrar historial)
  bool KeepWorkingChosen { get; } bool EndPromptShown { get; set; }
}
static class NotificationComposer { NotificationRequest? Compose(NotificationDue due, UserSettings s, ...); NotificationRequest Goal(); NotificationRequest StartPrompt(); NotificationRequest EndPrompt(); }
```
Comportamiento: un `SemaphoreSlim(1)` serializa todos los comandos. Tras cada comando: aplicar efectos al repositorio (DayStarted→Add, SegmentStarted/Closed→Upsert, SegmentDiscarded→Delete, DayEnded→Update), guardar snapshot (`ExitedCleanly=false`, salvo `ExitAsync` que lo marca true con ExitedAtUtc), recalcular totales del día local (StatisticsCalculator sobre segmentos de hoy + segmento en curso), reprogramar: `due = min(engine.NextDeadlineUtc, now+60 s)`; el callback hace `Tick` + checkpoint. Notificaciones: suprimidas si fuera del horario o día no laboral y !NotifyOutsideWorkHours, o si State == Paused. Tag = `seg-{SegmentId}` (cada toast nuevo del segmento reemplaza al anterior); al cerrarse un segmento se llama `Remove(tag)`. Objetivo diario: cuando TodayStanding cruza StandingGoal por primera vez en la fecha local → `Goal()` (fecha guardada en memoria y en snapshot JSON). Sonido: `ISoundPlayer.Play(cue, volume)` solo si SoundEnabled.

Textos exactos (Messages.resx):

| Caso | Título | Cuerpo | Botones |
|---|---|---|---|
| TransitionDue → Standing | Es momento de trabajar de pie | Llevas {min} min sentado. | Ya cambié · Posponer {snooze} min · +5 min |
| TransitionDue → Sitting | Es momento de sentarte | {Actividad actual} completado. | idem |
| TransitionDue → Movement | Camina o estírate durante {movMin} minutos | Buen momento para moverte. | idem |
| TransitionReminder | (mismo título que TransitionDue) | Recordatorio | idem |
| EarlyReminder | En {early} min te toca: {Próxima} | — | (sin botones) |
| Goal | ¡Has alcanzado tu objetivo diario! | {goal} min de pie hoy. | — |
| StartPrompt | ¿Comenzar jornada? | Tu horario empieza a las {HH:mm}. | Comenzar |
| EndPrompt | ¿Finalizar jornada? | Tu horario terminó a las {HH:mm}. | Finalizar · Seguir trabajando |

- [ ] **Step 1: Tests** (repos reales sobre `TestDb`, FakeClock, FakeScheduler con `RunDue(now)`, FakeNotificationService que guarda `Shown`/`Removed`)
```csharp
Start_persists_day_segment_and_snapshot
Confirm_persists_closed_segment_values: Advance 60m; scheduler.RunDue; Advance 2m; Confirm → repo segmento Sitting ActualSeconds 3720 Completed; nuevo Standing InProgress
Transition_toast_text_and_tag: tras 60m → Shown.Last Title "Es momento de trabajar de pie", Tag "seg-{id}", 3 botones
Toast_removed_when_segment_closes
Outside_hours_suppressed: reloj a 20:00 local → sin Shown; NotifyOutsideWorkHours=true → Shown
Goal_notified_once_per_day: perfil 60/60/5 en modo Auto con 2 ciclos de pie → 1 Goal; día siguiente de nuevo 1
Stale_activation_ignored  [Review Focus 3]: guardar id del 1er segmento; Confirm; HandleActivation(Confirm, idViejo) → estado/segmento actual sin cambios
Concurrent_commands_serialized  [Review Focus 4]: await Task.WhenAll(StartDayAsync(Sitting), StartDayAsync(Sitting)) → 1 WorkDay en repo, 1 segmento
Checkpoint_scheduled_within_60s: tras Start, FakeScheduler.LastDue ≤ 60s
Initialize_restores_after_clean_exit: Exit; nuevo SessionService sobre mismo TestDb; Advance 30m; Initialize → Running, pausa AppClosed 30m persistida
Initialize_crash_over_15m_reports_outcome: Current.LastRecovery == ClosedAfterCrash
Profile_change_mid_segment_keeps_plan: ApplySettingsAsync con perfil Principiante → Current.Engine.Planned 60m
Composer_texts: Compose(TransitionDue → Movement, movMin 5) Title == "Camina o estírate durante 5 minutos"; Posponer usa SnoozeMinutes
```
- [ ] **Step 2–4:** FAIL → implementar → PASS.
- [ ] **Step 5:** Commit `feat(app): servicio de sesión con persistencia y notificaciones`.

---

### Task 10: Perfiles y configuración

**Files:** Create `Profiles/ProfileService.cs`, `Settings/SettingsService.cs`, `Abstractions/IAutoStartService.cs`; Test `Application/ProfileServiceTests.cs`, `SettingsServiceTests.cs`.

**Interfaces — Produces:**
```csharp
class ValidationException(IReadOnlyList<string> errors) : Exception;   // mensajes en español
interface IAutoStartService { bool IsEnabled(); void SetEnabled(bool enabled); }
sealed class ProfileService {
  Task<IReadOnlyList<RoutineProfile>> GetAllAsync(); Task<RoutineProfile> GetActiveAsync();
  Task SetActiveAsync(Guid id); Task<RoutineProfile> CreateAsync(string name, RoutineDurations d);
  Task<RoutineProfile> DuplicateAsync(Guid id); Task UpdateAsync(RoutineProfile p); Task DeleteAsync(Guid id);
  event EventHandler? Changed; }
sealed class SettingsService { Task<UserSettings> GetAsync(); Task SaveAsync(UserSettings s); event EventHandler<UserSettings>? Changed; }
```
Reglas: Update/Delete de IsBuiltIn → ValidationException("Los perfiles integrados no se pueden modificar; duplícalo para personalizarlo."). Delete del activo → "No puedes eliminar el perfil activo." Nombre 1–40 chars, único (case-insensitive). Duraciones 1–240 min. Duplicate → nombre "{Nombre} (copia)", "(copia 2)"… SetActive/Update del activo → `SessionService.ApplySettingsAsync`. Validación settings: volumen 0–100, early 0–10, snooze 1–60, umbral 1–60, objetivos 0–600, WorkEnd > WorkStart, al menos un día laboral. `SaveAsync` aplica `IAutoStartService.SetEnabled(StartWithWindows)` y SessionService.

- [ ] **Step 1: Tests**: builtin_update_rejected · builtin_delete_rejected · active_delete_rejected · duplicate_names_copia_and_copia2 · duration_241_rejected · duplicate_name_rejected_case_insensitive · set_active_updates_session_durations_for_next_segment · save_settings_toggles_autostart (FakeAutoStartService) · invalid_hours_rejected (18:00–09:00) · no_workdays_rejected.
- [ ] **Step 2–4:** FAIL → implementar → PASS.
- [ ] **Step 5:** Commit `feat(app): perfiles y configuración con validación`.

---

### Task 11: Historial, estadísticas y CSV

**Files:** Create `History/HistoryService.cs`, `Statistics/StatisticsService.cs`, `Export/CsvExporter.cs`; Tests `Application/HistoryServiceTests.cs`, `StatisticsServiceTests.cs`, `CsvExporterTests.cs`.

**Interfaces — Produces:**
```csharp
record SegmentEdit(Guid Id, ActivityType Type, DateTime StartLocal, DateTime EndLocal, SegmentStatus Status);
enum EditError { None, NotFound, InProgress, EndBeforeStart, Overlaps }
sealed class HistoryService {
  Task<IReadOnlyList<SegmentRecord>> GetAsync(DateOnly from, DateOnly to);
  Task<EditError> EditAsync(SegmentEdit e); Task<EditError> DeleteAsync(Guid id); event EventHandler? Changed; }
sealed class StatisticsService { Task<StatisticsResult> GetAsync(StatsPeriod p, DateOnly? from = null, DateOnly? to = null); }  // incluye segmento en curso desde SessionService.Current
static class CsvExporter { Task WriteAsync(Stream output, IEnumerable<SegmentRecord> segs, TimeZoneInfo zone); }
```
Edición (§7 Historial): pausas recortadas al nuevo rango y las de fuera eliminadas; `PausedSeconds` = suma; `ActualSeconds = (End−Start) − Paused`; `IsManuallyEdited = true`; solape contra cualquier segmento salvo sí mismo. Status permitido en edición: Completed, EndedEarly, Skipped, Interrupted. Tras editar/eliminar → `SessionService.RefreshTodayAsync()`.
CSV: UTF-8 con BOM, `;`, CRLF, cabecera exacta `Id;Fecha;Actividad;Inicio;Fin;PlanificadoMin;RealMin;PausadoMin;Estado;Motivo;Editado`; Fecha `yyyy-MM-dd`, Inicio/Fin `yyyy-MM-ddTHH:mm:ss` locales; minutos con 1 decimal cultura es-CL (`12,5`); Estado: Completada / Terminada antes / Omitida / Interrumpida / En curso; Motivo: Transición planificada / Transición automática / Saltada / Cambio manual / Reinicio / Fin de jornada / Fin automático / Recuperación / (vacío); Editado: Sí / No; campos con `;`, `"` o salto de línea entre comillas dobles con `""`.

- [ ] **Step 1: Tests**: edit_clips_pauses (seg 10:00–11:00 con pausas 10:20–10:30 y 10:50–11:00; editar a 10:00–10:55 → pausas 10:20–10:30 y 10:50–10:55, PausedSeconds 900, ActualSeconds 2400, IsManuallyEdited) · edit_drops_pause_outside (editar a 10:00–10:40 → 1 pausa, Paused 600, Actual 1800) · edit_overlap_rejected · edit_end_before_start · edit_in_progress_rejected · delete_ok_and_in_progress_rejected · stats_service_includes_live_segment · csv_header_and_bom (primeros bytes EF BB BF) · csv_row_format (`…;60,0;45,5;14,5;Completada;Transición planificada;No`) · csv_escapes_quotes.
- [ ] **Step 2–4:** FAIL → implementar → PASS.
- [ ] **Step 5:** Commit `feat(app): historial editable, estadísticas y exportación CSV`.

---

### Task 12: Servicios de plataforma Windows

**Files:** Create `Infrastructure/Platform/*`; Create en Application `Abstractions/IIdleDetector.cs`, `ISystemEventsSource.cs`; Tests `Infrastructure/IdleMathTests.cs`, `ThreadingTimerSchedulerTests.cs`, `RegistryAutoStartServiceTests.cs`, `ToneSynthTests.cs`.

**Interfaces — Produces:**
```csharp
interface IIdleDetector { DateTimeOffset GetLastInputUtc(); }
interface ISystemEventsSource : IDisposable { event EventHandler? SessionLocked, SessionUnlocked, Suspending, Resumed, TimeChanged; }
sealed class SystemClock : IClock                     // Stopwatch.GetTimestamp, TimeZoneInfo.Local (ClearCachedData en TimeChanged)
sealed class ThreadingTimerScheduler : ITimerScheduler, IDisposable
static class IdleMath { DateTimeOffset ToUtc(uint lastInputTick, uint nowTick, DateTimeOffset nowUtc); }  // maneja wrap de 32 bits
sealed class Win32IdleDetector : IIdleDetector       // P/Invoke GetLastInputInfo + (uint)Environment.TickCount
sealed class SystemEventsSource : ISystemEventsSource // SystemEvents.SessionSwitch/PowerModeChanged/TimeChanged; Dispose desuscribe
sealed class RegistryAutoStartService(string runKeyPath, string exePath) : IAutoStartService   // valor "StandFlow" = "\"{exe}\" --minimized"
sealed class ToastNotificationService : INotificationService, IDisposable  // ToastContentBuilder; argumentos action=<NotificationAction>&segment=<guid>; Group "standflow"; Audio silent
static class ToneSynth { byte[] CreateWav(SoundCue cue, int volume); }   // PCM 16-bit 44.1 kHz mono; Transition: 660→880 Hz 2×150 ms; Reminder: 880 Hz 120 ms; Goal: 523/659/784 Hz 3×140 ms; fade 10 ms; amplitud = volume/100
sealed class WavSoundPlayer : ISoundPlayer           // System.Media.SoundPlayer con MemoryStream, en Task.Run; errores se loguean y se ignoran
static class PlatformCleanup { void Run(IAutoStartService a); }   // quita Run y ToastNotificationManagerCompat.Uninstall() — usado por --cleanup
```
- [ ] **Step 1: Tests**: IdleMath_simple (now 10_000, last 4_000 → nowUtc−6 s) · IdleMath_wrap (now 1_000, last uint.MaxValue−999 → −2 s) · scheduler_fires_once (due 50 ms, espera ≤ 2 s) · scheduler_dispose_cancels · autostart_roundtrip en `HKCU\Software\StandFlowTests\Run` (borrar la clave en Dispose del test) · tone_volume_zero_is_silent (todas las muestras 0) · tone_header_is_RIFF_WAVE y longitud = 44 + muestras×2.
- [ ] **Step 2–4:** FAIL → implementar → PASS.
- [ ] **Step 5:** Commit `feat(infra): servicios de plataforma Windows`.

---

### Task 13: Monitores: inactividad, eventos de sistema y horario

**Files:** Create `Application/Monitoring/IdleMonitor.cs`, `SystemEventsBridge.cs`, `WorkdayGuard.cs`; Tests `Application/IdleMonitorTests.cs`, `WorkdayGuardTests.cs`, `SystemEventsBridgeTests.cs`.

**Interfaces — Produces:**
```csharp
sealed class IdleMonitor : IDisposable { void Start(); }        // cada 15 s vía ITimerScheduler, solo si IdleAutoPause y State ∈ {Running, Awaiting, Paused(Idle)}
sealed class SystemEventsBridge : IDisposable { void Start(); } // Lock→AutoPause(Lock), Unlock→AutoResume(Lock), Suspending→AutoPause(Suspend), Resumed→AutoResume(Suspend), TimeChanged→ClockChanged
sealed class WorkdayGuard : IDisposable { void Start(bool appJustStarted); }  // evalúa WorkdayPolicy en NextCheckUtc y tras cada SessionService.Changed relevante
```
IdleMonitor: si `now − lastInput ≥ umbral` y Running/Awaiting → `AutoPauseAsync(Idle, lastInput)`; si Paused(Idle) y `now − lastInput < 15 s` → `AutoResumeAsync(Idle)`. WorkdayGuard: StartPrompt → toast StartPrompt y recordar fecha; EndPrompt → toast EndPrompt, `EndPromptShown = true`, `Current.EndPromptActive`; AutoEnd → `AutoEndAsync`. Activaciones StartDay/EndDay/KeepWorking llegan por `SessionService.HandleActivationAsync` (StartDay usa Sitting).

- [ ] **Step 1: Tests**: idle_pauses_retroactively (lastInput = now−6 m → segmento con pausa Idle desde now−6 m) · idle_resumes_on_input · idle_disabled_by_setting · lock_unlock_bridge · suspend_resume_bridge · guard_start_prompt_once_per_day · guard_end_prompt_then_autoend_after_30m_idle · guard_keep_working_blocks_autoend · guard_midnight_autoend.
- [ ] **Step 2–4:** FAIL → implementar → PASS.
- [ ] **Step 5:** Commit `feat(app): monitores de inactividad, sistema y horario`.

---

### Task 14: Shell de escritorio (host, instancia única, tema, navegación, bandeja)

**Files:** Create `Desktop/App.xaml(.cs)`, `app.manifest` (PerMonitorV2, Win10/11 supportedOS), `Hosting/*`, `Services/*`, `Tray/*`, `Views/MainWindow.xaml`, páginas vacías con su ViewModel, `Resources/Colors.xaml`, `Strings.resx`.

**Interfaces — Produces:**
```csharp
sealed class SingleInstanceGuard : IDisposable { static SingleInstanceGuard? TryAcquire(Action onActivateRequested); static void SignalExisting(); }
sealed class UiDispatcher { void Post(Action a); }     // marshal de SessionService.Changed al hilo UI
sealed class ThemeService { void Apply(AppTheme t); }  // ApplicationThemeManager.Apply + SystemThemeWatcher para System
sealed class NavigationService { void Navigate(Type pageType); void ShowWindow(); }
sealed class TrayViewModel : ObservableObject { string Header; string Remaining; string PauseResumeLabel; IAsyncRelayCommand PauseResumeCommand, NextCommand, ExitCommand; IRelayCommand OpenDashboardCommand, OpenSettingsCommand; }
static class TrayIconFactory { ImageSource Create(Color fill); }   // círculo con silueta simple; color por actividad o gris en pausa/Idle
```
Arranque (`App.OnStartup`): args `--cleanup` → `PlatformCleanup.Run` y salir 0; si `TryAcquire` falla → `SignalExisting()` y salir. Host: Serilog (archivo `logs/standflow-.log`, RollingInterval.Day, retainedFileCountLimit 14, fileSizeLimitBytes 10 MB, rollOnFileSizeLimit), DI (Infrastructure, servicios Application como singletons, ViewModels transient salvo Dashboard/Tray singleton), `DatabaseInitializer` (si falla: MessageBox "No se pudo abrir la base de datos…" con ruta de logs y salir con código 1), `SessionService.InitializeAsync`, monitores `Start()`, tema. `GlobalExceptionHandler` registra los tres handlers (§10): log + checkpoint + `MessageBox` amable; `DispatcherUnhandledException.Handled = true` salvo `OutOfMemoryException`. `--minimized` → no mostrar ventana. MainWindow: `FluentWindow` + `TitleBar` + `NavigationView` (Dashboard `Home24`, Rutinas `TaskListLtr24`, Estadísticas `DataBarVertical24`, Historial `History24`; footer Configuración `Settings24`), `MinWidth 900`, `MinHeight 600`; Closing → si MinimizeToTrayOnClose cancelar y ocultar. Tray: `TaskbarIcon` de H.NotifyIcon con ContextMenu (Header deshabilitado, Restante deshabilitado, separador, Pausar/Reanudar, Siguiente actividad, separador, Abrir dashboard, Configuración, separador, Salir); tooltip y icono se actualizan en `Changed` y cada 30 s con `DispatcherTimer`; doble clic abre el dashboard. Salir → `SessionService.ExitAsync()`, dispose de monitores/host/tray, `Shutdown()`.

- [ ] **Step 1:** Implementar.
- [ ] **Step 2:** Build sin warnings + tests verdes.
- [ ] **Step 3: Verificación manual** (usar la skill `run`): lanzar `dotnet run --project src/StandFlow.Desktop`; comprobar: ventana con 5 secciones navegables con teclado; cerrar ventana → icono sigue en bandeja; lanzar segunda instancia → aparece la ventana de la primera y la segunda termina; menú de bandeja muestra todos los ítems; "Salir" termina el proceso; existe `%LocalAppData%\StandFlow\standflow.db` y un log del día. Tema oscuro/claro se aplica al cambiar el de Windows.
- [ ] **Step 4:** Commit `feat(desktop): shell, bandeja, instancia única y tema`.

---

### Task 15: Rutinas y Configuración

**Files:** Modify `Views/RoutinesPage.xaml`, `SettingsPage.xaml` y sus ViewModels.

**Interfaces — Consumes:** ProfileService, SettingsService, RoutineEstimator, ThemeService, AppPaths.
- Rutinas: lista de tarjetas (nombre, 3 chips de color con minutos, insignia "Activo"/"Integrado"); acciones Usar, Editar (deshabilitado en integrados), Duplicar, Eliminar (ContentDialog de confirmación); formulario de edición/creación con `NumberBox` 1–240 por actividad y `ToggleSwitch` Movimiento; sección Horario (7 `ToggleButton` L M X J V S D, dos selectores de hora), Objetivos (de pie, movimiento); panel Estimación que se recalcula al cambiar valores (`RoutineEstimator` sobre WorkEnd−WorkStart) mostrando minutos y % por actividad y "Cumple / No cumple tu objetivo de pie". Errores de `ValidationException` en un `InfoBar` de error.
- Configuración: campos de §7 Configuración; "Probar sonido" → `ISoundPlayer.Play(Transition, volumen)`; "Abrir carpeta de datos" → `Process.Start("explorer.exe", paths.DataDirectory)`; al elegir Automática, `ContentDialog` "Con transición automática se registrarán actividades sin que confirmes el cambio de postura." [Activar] [Cancelar]. Guardado explícito con botón Guardar (deshabilitado sin cambios); tema se aplica al guardar.

- [ ] **Step 1:** Implementar. - [ ] **Step 2:** Build + tests.
- [ ] **Step 3: Verificación manual:** crear, duplicar, editar, eliminar perfil; intentar editar uno integrado (deshabilitado) y eliminar el activo (error); estimación cambia en vivo; cambiar tema; activar/desactivar inicio con Windows y comprobar `HKCU\...\Run` con `reg query`.
- [ ] **Step 4:** Commit `feat(desktop): rutinas y configuración`.

---

### Task 16: Dashboard

**Files:** Create `Controls/CircularTimer.cs`, `Controls/DayTimeline.cs`; Modify `Views/DashboardPage.xaml`, `ViewModels/DashboardViewModel.cs`.

**Interfaces — Produces:**
```csharp
class CircularTimer : FrameworkElement { DP double Progress (0–1); DP Brush RingBrush; DP Brush TrackBrush; DP double Thickness = 14; DP string CenterText; DP string Caption; }  // OnRender con ArcSegment
class DayTimeline : FrameworkElement { DP IReadOnlyList<TimelineBlock> Blocks; }  // OnRender, alto 24, tooltip por bloque
sealed partial class DashboardViewModel : ObservableObject {
  // propiedades: StateText, CurrentActivityText, NextActivityText, RemainingText ("mm:ss" o "+mm:ss" en sobretiempo), Progress, ActivityBrush,
  // IsIdle, IsRunning, IsPaused, IsAwaiting, AwaitingTitle, TodaySittingText, TodayStandingText, TodayMovementText, GoalText ("55 / 120 min"), GoalProgress,
  // DistributionSeries (LiveCharts PieSeries ×3), TimelineBlocks, EndPromptVisible, RecoveryMessage, SelectedInitialActivity
  // comandos: StartDay, Pause, Resume, Skip, Confirm, Snooze, Extend(int), SwitchTo(ActivityType), Reset, EndDay (ContentDialog de confirmación), KeepWorking, DismissRecovery
}
```
Layout según el boceto de §7. Banner de espera: `InfoBar`/Card con AwaitingTitle (mismo texto que el toast) y botones Ya cambié / Posponer {n} min / +5 min. Banner fin de jornada con Finalizar / Seguir trabajando. InfoBar de recuperación si `LastRecovery == ClosedAfterCrash` ("La sesión anterior se cerró inesperadamente; se guardó hasta {hora}.") o `ClosedDayAfterExit`. Botones "Cambiar a" deshabilitan la actividad actual. Atajos: Espacio pausa/reanuda, Ctrl+→ salta (`InputBindings` en la página). `DispatcherTimer` 1 s solo con `IsVisible` (suscribirse a `IsVisibleChanged`); totales del día y timeline se refrescan con `Changed` y cada 30 s. Todos los botones con `AutomationProperties.Name`.

- [ ] **Step 1:** Implementar.
- [ ] **Step 2:** Build + tests.
- [ ] **Step 3: Verificación manual** creando en Rutinas (Task 15) un perfil "Prueba" de 1/1/1 min y activándolo: Comenzar jornada → anillo azul avanza; a 1 min aparece banner y toast; "Ya cambié" → verde; Pausar → gris, el tiempo no avanza; Saltar; Cambiar a Movimiento; +5 min; Finalizar jornada → Idle; totales, dona y línea temporal reflejan lo hecho. Cerrar ventana 2 min y volver: el tiempo sigue correcto. Borrar el perfil de prueba.
- [ ] **Step 4:** Commit `feat(desktop): dashboard con temporizador circular y línea temporal`.

---

### Task 17: Estadísticas e Historial (UI)

**Files:** Modify `Views/StatisticsPage.xaml`, `HistoryPage.xaml`, Create `SegmentEditDialog.xaml`; ViewModels.

- Estadísticas: `ComboBox`/SegmentedControl con los 7 periodos (§6 spec) + dos `DatePicker` visibles en Rango; 8 tarjetas (Sentado, De pie, Movimiento, Promedio diario [los 3 en una tarjeta], Objetivos completados "x de y días", Sesiones completadas, Sesiones omitidas, Cumplimiento %); gráficos LiveCharts2: `StackedColumnSeries` por día (3 series con colores semánticos), `PieSeries` distribución, `LineSeries` minutos de pie por día + línea punteada del objetivo. Colores y texto de ejes ajustados a tema claro/oscuro (re-crear paints al cambiar tema). Botón "Exportar CSV" → `SaveFileDialog` (nombre `standflow-{from:yyyyMMdd}-{to:yyyyMMdd}.csv`) → `CsvExporter`; `Snackbar` de éxito/error.
- Historial: rango (DatePicker desde/hasta, por defecto últimos 7 días), `DataGrid` de solo lectura con columnas Fecha, Actividad (chip color), Inicio, Fin, Planificado, Real, Pausado, Estado, Motivo, Editado; ordenable; botones Editar/Eliminar por fila (deshabilitados en la fila InProgress); diálogo de edición con tipo, fecha+hora inicio/fin, estado; mapear `EditError` a mensajes: "No encontrado", "No se puede editar la actividad en curso", "La hora de fin debe ser posterior al inicio", "Se solapa con otra actividad registrada".
- Ambas páginas cargan datos async con indicador `ProgressRing` y sin bloquear la UI; se refrescan con `HistoryService.Changed`/`SessionService.Changed` cuando están visibles.

- [ ] **Step 1:** Implementar. - [ ] **Step 2:** Build + tests.
- [ ] **Step 3: Verificación manual:** con datos generados durante Task 15 (no sembrar datos ficticios): todos los filtros cambian números; exportar CSV y abrirlo en Excel con acentos correctos; editar un registro (pausas se recortan, marca Editado), intentar solape (error), eliminar con confirmación.
- [ ] **Step 4:** Commit `feat(desktop): estadísticas e historial`.

---

### Task 18: Distribución y documentación

**Files:** Create `tools/make-icon.ps1` (System.Drawing; ICO 16/24/32/48/64/256 con silueta de escritorio de pie sobre fondo verde `#1E9E5A`), `src/StandFlow.Desktop/Resources/Assets/standflow.ico` (generado y commiteado; `ApplicationIcon`), `build.ps1`, `installer/StandFlow.iss`, `README.md`, `docs/INSTALL.md`.

- `build.ps1 [-Version 1.0.0] [-SkipInstaller]`: `dotnet test` (aborta si falla) → `dotnet publish src/StandFlow.Desktop -c Release -r win-x64 --self-contained -p:PublishReadyToRun=true -o artifacts/publish` → ZIP `artifacts/StandFlow-{v}-portable.zip` con `portable.txt` → `ISCC.exe` (buscar en `${env:LOCALAPPDATA}\Programs\Inno Setup 6` y `${env:ProgramFiles(x86)}\Inno Setup 6`; si no está, mensaje "Instala Inno Setup: winget install JRSoftware.InnoSetup") → `artifacts/StandFlow-{v}-setup.exe`.
- `StandFlow.iss`: AppId GUID fijo; `PrivilegesRequired=lowest`; `DefaultDirName={localappdata}\Programs\StandFlow`; `AppMutex=StandFlow.SingleInstance`; `CloseApplications=yes`; `[Icons]` menú Inicio con `AppUserModelID: "StandFlow.App"`; `[Tasks]` autostart (marcada) → `[Registry]` HKCU Run `StandFlow` = `"{app}\StandFlow.exe" --minimized` con `uninsdeletevalue`; `[Run]` lanzar al terminar; `[UninstallRun]` `StandFlow.exe --cleanup`; `[Code]` en `CurUninstallStepChanged(usPostUninstall)`: `MsgBox('¿Eliminar también tus datos e historial?', mbConfirmation, MB_YESNO)` con defecto No → `DelTree(ExpandConstant('{localappdata}\StandFlow'), True, True, True)`.
- README: requisitos (SDK 10.0.400+, Windows 10 19041+), estructura, `dotnet build/test/run`, migraciones (`dotnet ef migrations add <Nombre> -p src/StandFlow.Infrastructure -s src/StandFlow.Infrastructure`), `build.ps1`, ubicación de datos y logs, dependencias y versiones, decisiones clave (enlace al spec).
- INSTALL: instalador (aviso SmartScreen → "Más información → Ejecutar de todas formas"), portable (descomprimir, datos en `data\`), inicio con Windows, desinstalar (y qué pasa con los datos), dónde están logs.

- [ ] **Step 1:** Instalar Inno Setup si falta (`winget install JRSoftware.InnoSetup`, pide confirmación al usuario).
- [ ] **Step 2:** Implementar archivos.
- [ ] **Step 3:** Run `./build.ps1`. Expected: tests verdes, `artifacts/StandFlow-1.0.0-portable.zip` y `artifacts/StandFlow-1.0.0-setup.exe` existen.
- [ ] **Step 4: Verificación manual:** instalar → acceso directo en Inicio, arranca, toast con nombre "StandFlow" e icono; clave Run presente; reiniciar sesión → arranca minimizado en bandeja; desinstalar → proceso cerrado, archivos y clave Run eliminados, pregunta por datos. Portable: descomprimir en carpeta temporal, ejecutar, se crea `data\standflow.db` allí.
- [ ] **Step 5:** Agregar `artifacts/` a `.gitignore`. Commit `build: publicación portable, instalador y documentación`.

---

## Cierre

Tras Task 18: revisión completa de la rama (superpowers:requesting-code-review) contra el spec y la sección Review Focus; ejecutar `./build.ps1` de nuevo y dejar la app instalada para uso diario.
