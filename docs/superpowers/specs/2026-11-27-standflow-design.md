# StandFlow — Diseño

Fecha: 2026-11-27 · Estado: borrador para aprobación

## 1. Intención

App de escritorio **de uso personal** para Windows 10/11 que guía la alternancia sentado → de pie → movimiento durante la jornada laboral, registra el tiempo **realmente** pasado en cada postura y muestra progreso y estadísticas. Inspirada en el concepto de Stao (no se copia su marca, nombre, iconos ni arte).

Éxito = el autor la usa a diario sin fricción: arranca con Windows, vive en la bandeja, avisa en el momento justo, no miente sobre el tiempo registrado y no consume recursos.

### Objetivos
- Temporizador fiable basado en marcas de tiempo + reloj monotónico, robusto a suspensión, bloqueo, reinicio de la app y cambios de reloj.
- Dashboard, rutinas/perfiles, estadísticas, historial editable, notificaciones nativas, bandeja, inicio con Windows.
- 100 % offline, sin telemetría.
- Portable + instalador por usuario.

### No objetivos
- Multiusuario, sincronización, nube, cuentas, actualizaciones automáticas.
- Integración con hardware de escritorios motorizados.
- Localización a otros idiomas (UI solo en español; textos centralizados en `.resx` para no cerrar la puerta).
- Firma de código.

### Anti-objetivos (fallaría aunque "funcione")
- Registrar como "de pie" tiempo que el usuario no confirmó estar de pie (salvo modo auto-transición activado explícitamente).
- Contar tiempo de suspensión/apagado como actividad.
- Notificaciones duplicadas, en ráfaga o fuera del horario laboral.
- Consumo de CPU perceptible con la ventana cerrada; efectos visuales que causen glitches de render.
- Botones sin comportamiento, datos de ejemplo o TODOs en funcionalidades declaradas completas.

## 2. Enfoques considerados

| | Enfoque | Trade-off | Decisión |
|---|---|---|---|
| **A** | WPF unpackaged + `Microsoft.Toolkit.Uwp.Notifications` (AUMID vía acceso directo) + Inno Setup per-user + ZIP portable | Ligero, sin admin, sin certificados; toasts algo menos ricos que WinAppSDK | **Elegido por el usuario** |
| B | MSIX | Notificaciones/startup nativos y desinstalación perfecta, pero exige certificado autofirmado confiado y portable aparte | Descartado |
| C | Windows App SDK `AppNotificationManager` + Inno | API moderna, +30–40 MB de runtime y modo unpackaged delicado | Descartado |

## 3. Restricciones y stack (versiones verificadas en nuget.org el 2026-11-27)

- SDK instalado: .NET **10.0.400**. TFM: `net10.0-windows10.0.19041.0` (necesario para toasts), `win-x64`.
- WPF-UI **4.3.0** · CommunityToolkit.Mvvm **8.4.2** · Microsoft.EntityFrameworkCore.Sqlite / .Design **10.0.15** (se fija la línea 10.x LTS; EF 11 se descarta) · LiveChartsCore.SkiaSharpView.WPF **2.2.0** (si da problemas con WPF-UI/.NET 10, bajar a 2.0.5) · H.NotifyIcon.Wpf **2.4.1** · Microsoft.Extensions.Hosting **10.0.15** (DI + ciclo de vida) · Serilog.Extensions.Hosting **10.0.0** + Serilog.Sinks.File **7.0.0** · Microsoft.Toolkit.Uwp.Notifications **7.1.3** · xunit.v3 **4.0.3**.
- El constructor debe confirmar que todo restaura y compila juntos al crear la solución (fase 0) antes de avanzar.
- Sin trimming (WPF no lo soporta). Publicación self-contained en carpeta (no single-file, por SQLite nativo y simplicidad).
- Inno Setup 6 se instala como herramienta de build (`winget install JRSoftware.InnoSetup`).

## 4. Arquitectura

```
StandFlow.Domain          (sin dependencias)  entidades, enums, máquina de estados (TimerEngine), cálculos puros de estadísticas, IClock
StandFlow.Application     (→ Domain)          casos de uso/servicios: SessionService, ProfileService, SettingsService, StatisticsService,
                                               HistoryService, CsvExporter; interfaces de repositorio e interfaces de plataforma
                                               (INotificationService, IIdleDetector, ISystemEventsSource, IAutoStartService, ISoundPlayer)
StandFlow.Infrastructure  (→ Application)     EF Core DbContext + migraciones + repositorios, SystemClock, implementaciones Win32
                                               (GetLastInputInfo, SystemEvents, registro HKCU Run, toasts, sonido), rutas de datos
StandFlow.Desktop         (→ todas)           App WPF: Host, DI, Views, ViewModels, bandeja, single-instance, temas
StandFlow.Tests           (→ Domain, Application, Infrastructure)  xUnit v3, FakeClock, SQLite in-memory
```

- MVVM con CommunityToolkit.Mvvm (`ObservableObject`, `[RelayCommand]`). Navegación con `NavigationView` de WPF-UI (menú lateral): Dashboard, Rutinas, Estadísticas, Historial, Configuración.
- Sin MediatR, sin CQRS, sin capa de mapeo: servicios directos (evitar sobreingeniería).
- El motor del temporizador vive en un servicio singleton independiente de la ventana; la ventana se puede cerrar (oculta) sin afectarlo.

## 5. Modelo de dominio

**ActivityType**: `Sitting`, `Standing`, `Movement`.
Colores: Sitting azul `#2F6FED`, Standing verde `#1E9E5A`, Movement naranja `#F08A24`, Pausado gris `#8A8F98` (ajustar tonos para contraste AA en claro/oscuro).

**RoutineProfile**: Id, Name, SittingMinutes, StandingMinutes, MovementMinutes, MovementEnabled, IsBuiltIn.
Semillas: Principiante 45/10/5, Equilibrado 35/20/5, Moderado 60/30/5 (**perfil activo por defecto**, coincide con la "configuración predeterminada" del spec), Personalizado 60/30/5 editable.
Los integrados (Principiante, Equilibrado, Moderado) son de solo lectura y se pueden **duplicar**; "Personalizado" y los creados por el usuario tienen CRUD completo. No se puede eliminar el perfil activo; si se elimina el último personalizado queda Moderado. Rango válido por actividad: 1–240 min.

**UserSettings** (fila única): ActiveProfileId, WorkDays (flags L–D, por defecto L–V), WorkStart/WorkEnd (09:00–18:00), DailyStandingGoalMinutes (120), DailyMovementGoalMinutes (opcional, 0 = sin objetivo), TransitionMode (`ManualConfirm` por defecto | `Auto`), Theme (`System` | `Light` | `Dark`), SoundEnabled, SoundVolume (0–100), EarlyReminderMinutes (0 = off; por defecto 1), SnoozeMinutes (5), IdleAutoPause (on), IdleThresholdMinutes (5), PauseOnLock (on), StartWithWindows (on al instalar), MinimizeToTrayOnClose (on), NotifyOutsideWorkHours (off).

**WorkDay** (jornada): Id, LocalDate (fecha local de inicio), StartedUtc, EndedUtc?, ProfileSnapshot (duraciones vigentes al inicio, JSON). *(Decisión del diseñador)* Se permiten **varias jornadas por fecha** (p. ej. terminar y volver a empezar en la tarde); estadísticas, objetivo diario y línea temporal agrupan por **fecha local**, no por jornada. Solo puede haber una jornada abierta a la vez.

**ActivitySegment** (historial, una fila por actividad): Id, WorkDayId, Type, StartUtc, EndUtc?, PlannedSeconds (incluye extensiones), ActualSeconds (tiempo activo, sin pausas), PausedSeconds, Status, EndReason, IsManuallyEdited.
- **Status**: `InProgress`, `Completed`, `EndedEarly`, `Skipped`, `Interrupted`. Regla única de cierre (*decisión del diseñador*):
  - Si el tiempo activo ≥ planificado → `Completed`, sea cual sea el motivo (confirmar, saltar o cambiar estando en espera, fin de jornada).
  - Si no, por "Saltar" → `Skipped`; por cambio manual, fin de jornada o reinicio → `EndedEarly`.
  - Cierre por recuperación tras crash → `Interrupted`.
  - Segmentos con < 30 s de tiempo activo cerrados por cambio manual o reinicio se **descartan** (no ensucian el historial).
- **EndReason**: `PlannedTransition`, `AutoTransition`, `Skip`, `ManualSwitch`, `Reset`, `DayEnded`, `DayAutoEnded`, `RecoveredAfterCrash`.
- Cumplimiento % excluye los segmentos con EndReason `Reset`, `DayEnded`, `DayAutoEnded` y `RecoveredAfterCrash` (no son decisiones de saltarse una postura).

**PauseInterval** (fuente de verdad de las pausas; `PausedSeconds` es su suma desnormalizada): SegmentId, StartUtc, EndUtc, Reason (`Manual`, `Idle`, `Lock`, `Suspend`, `AppClosed`, `Recovery`).

**TimerSnapshot** (fila única, estado recuperable): State, CurrentSegmentId, NextType, ActiveSecondsAtCheckpoint, LastCheckpointUtc, SnoozedUntilUtc?, AwaitingSinceUtc?.

Tiempos en UTC en la BD; conversión a local solo en presentación y en agrupación por día.

## 6. Máquina de estados (TimerEngine, en Domain)

Estados:
- `Idle` — sin jornada activa.
- `Running(activity)` — contando.
- `Paused(activity, reason)` — no cuenta tiempo activo.
- `AwaitingConfirmation(current, next)` — se cumplió lo planificado y el modo es ManualConfirm; **el tiempo sigue contando como la actividad actual** (sobretiempo), porque el usuario aún no confirmó el cambio.

Transiciones:

| Desde | Evento | Hacia | Efecto |
|---|---|---|---|
| Idle | StartDay | Running(Sitting*) | crea WorkDay + segmento. *Actividad inicial elegible en el dashboard, por defecto Sitting |
| Running | Pause / Idle / Lock / Suspend | Paused | abre PauseInterval |
| Paused | Resume / ActivityDetected / Unlock / PowerResume | estado previo | cierra PauseInterval. Pausa `Manual` solo se reanuda manualmente; las automáticas se reanudan solas |
| Running | Elapsed ≥ Planned, modo Manual | AwaitingConfirmation | notificación "Es momento de…" |
| Running | Elapsed ≥ Planned, modo Auto | Running(next) | cierra segmento `Completed/AutoTransition`, abre siguiente |
| Awaiting | Confirm | Running(next) | cierra `Completed/PlannedTransition` |
| Awaiting | Snooze | Awaiting | solo silencia: no cambia lo planificado; re-notifica una vez en now+SnoozeMinutes |
| Running | Extend(+N min) | Running | PlannedSeconds += N (N: 5, 10, 15) |
| Awaiting | Extend(+N min) | Running | **N minutos desde ahora**: PlannedSeconds = activo actual + N (el sobretiempo ya transcurrido queda incluido en lo planificado) |
| Running/Paused/Awaiting | Skip | Running(next) | cierra según la regla única de cierre, razón `Skip` |
| cualquiera≠Idle | SwitchTo(type) | Running(type) | cierra según la regla única, razón `ManualSwitch`; el ciclo continúa desde `type` |
| Running/Paused | Reset | Running(mismo) | cierra el segmento con lo acumulado (razón `Reset`) y abre uno nuevo del mismo tipo (no se pierde tiempo real) |
| cualquiera≠Idle | EndDay | Idle | cierra segmento (razón `DayEnded`), cierra WorkDay |
| cualquiera≠Idle | AutoEnd(t) | Idle | cierra segmento y jornada en el instante `t` (razón `DayAutoEnded`); el tiempo posterior a `t` no se registra |
| Running/Awaiting/Paused | AppExit | Paused(`AppClosed`) | ver "Salir y volver" |

**Fin automático de jornada** (*decidido por el usuario*):
1. A la hora WorkEnd, si hay jornada abierta: toast único "¿Finalizar jornada?" [Finalizar] [Seguir trabajando] y banner en el dashboard.
2. Si no responde y después de WorkEnd hay ≥ 30 min de inactividad continua → AutoEnd en el **último input** (el periodo inactivo no se cuenta).
3. A las 00:00 locales → AutoEnd en el último input si estaba inactivo, o a las 23:59:59 si estaba activo. Al reanudar actividad pasada la medianoche no se crea jornada automáticamente.
"Seguir trabajando" desactiva el paso 2 para esa jornada; la medianoche aplica siempre. El motor programa estos instantes en su único timer (no polling).

**Salir y volver** (*decidido por el usuario*): "Salir" pausa la actividad (PauseInterval `AppClosed`), hace checkpoint y termina. Al reabrir:
- Misma fecha local → se retoma la misma actividad donde quedó; el tiempo fuera queda como pausa `AppClosed`; vuelve a Running (o Awaiting si ya había alcanzado lo planificado).
- Otra fecha → la jornada se cierra en el instante de salida (`DayEnded`), estado Idle.
El snapshot distingue salida voluntaria (`ExitedCleanly = true`) de cierre inesperado; solo este último aplica la regla de recuperación de 15 min.

Ciclo: Sitting → Standing → Movement → Sitting. Con Movement desactivado: Sitting ↔ Standing.

Reglas específicas:
- Durante **Movement** no se pausa por inactividad ni por bloqueo (el usuario está lejos del teclado a propósito). Sí por suspensión.
- Inactividad: al detectar ausencia, la pausa se fecha **retroactivamente** desde el último input (GetLastInputInfo), para no contar el umbral como actividad.
- Durante `AwaitingConfirmation` la inactividad tampoco descuenta sobretiempo si el usuario se fue: si hay inactividad > umbral, se pausa igual que Running.

### Cálculo de tiempo
- `IClock` expone `UtcNow` (pared) y `MonotonicTicks` (`Stopwatch.GetTimestamp`).
- Tiempo activo del segmento = `ActiveSecondsAtLastResume + (Monotonic now − MonotonicAtLastResume)`. Nunca se decrementa un contador.
- `EndUtc` del segmento = `StartUtc + Activo + Pausado` (derivado), no `DateTime.UtcNow`; así un cambio de reloj de pared no infla ni encoge duraciones. Ante `SystemEvents.TimeChanged` se re-ancla la referencia pared↔monotónico y se registra en el log.
- **Suspensión/hibernación**: `PowerModes.Suspend` → pausa (`Suspend`) inmediata y checkpoint. `Resume` → el hueco se registra como PauseInterval y se reanuda. Como red de seguridad, si al reanudar el monotónico avanzó > 2 min respecto a un checkpoint sin evento de suspensión, el exceso se trata como pausa.
- **Cambio de fecha**: la jornada pertenece a su fecha local de inicio. Si una jornada sigue abierta al abrir la app un día posterior, se cierra automáticamente en el último checkpoint (`DayEnded`). Las estadísticas recortan segmentos por los límites de cada día local, así un segmento que cruza medianoche se reparte correctamente.

### Programación sin polling
- El motor programa **un único timer** (`ITimerScheduler`, implementado con `System.Threading.Timer`) al próximo instante relevante: fin planificado, recordatorio anticipado, fin de snooze, checkpoint.
- Checkpoint a BD cada 60 s mientras corre + en cada transición.
- La UI actualiza el reloj circular con un `DispatcherTimer` de 1 s **solo mientras la ventana está visible**. El tooltip de la bandeja se refresca cada 30 s y al abrir el menú.
- Detección de inactividad: único polling permitido, `GetLastInputInfo` cada 15 s (Windows no ofrece evento), solo con IdleAutoPause activo y jornada en curso.

### Recuperación ante cierre inesperado
Al iniciar, si `TimerSnapshot` tiene jornada activa y `ExitedCleanly = false`:
- Misma fecha local y último checkpoint < 15 min: se restaura el estado; el hueco desde el checkpoint se registra como pausa `Recovery`. Si estaba Running, se reanuda.
- Si no: el segmento se cierra en el checkpoint como `Interrupted/RecoveredAfterCrash`; si cambió la fecha, también se cierra la jornada; se queda en Idle y se informa con un InfoBar en el dashboard.

## 7. Pantallas

**Dashboard** (ventana mínima ~900×600, redimensionable):
```
┌ NavigationView ┬──────────────────────────────────────────────┐
│ ▣ Dashboard    │  ╭──────────╮   Actividad: DE PIE (verde)     │
│ ☰ Rutinas      │  │  23:41   │   Próxima: Movimiento (5 min)   │
│ ▤ Estadísticas │  │ restante │   [Pausar] [Saltar] [+5 min]    │
│ ⏱ Historial    │  ╰──────────╯   Cambiar a: (Sentado)(De pie)(Mov.)│
│                │  Hoy: Sentado 2:10 · De pie 0:55 · Mov 0:15   │
│ ⚙ Configuración│  Objetivo de pie: ███████░░░ 55/120 min       │
│                │  Distribución (dona)  │ Línea temporal del día │
│                │  [Finalizar jornada]                           │
└────────────────┴──────────────────────────────────────────────┘
```
- Anillo circular propio (Path/ArcSegment) coloreado por actividad; gris en pausa.
- En AwaitingConfirmation, banner destacado: "Es momento de ponerte de pie" [Ya cambié] [Posponer 5 min] [+5 min].
- Línea temporal: barra horizontal de la jornada con bloques por segmento (color) y huecos de pausa en gris; control propio, no LiveCharts.
- Estado Idle: botón grande "Comenzar jornada" + selector de actividad inicial.

**Rutinas**: lista de perfiles (tarjetas), seleccionar activo, crear/duplicar/editar/eliminar; días laborales, horario, objetivos diarios; **estimación**: según la duración de la jornada y el ciclo del perfil, se muestran los minutos y porcentajes estimados sentado/de pie/movimiento y si alcanza el objetivo de pie. Cambiar el perfil con una jornada en curso aplica desde el próximo segmento.

**Estadísticas**: filtros Hoy, Ayer, Esta semana, Semana anterior, Este mes, Mes anterior, Rango (dos DatePicker). Semana empieza el lunes. Tarjetas: total sentado/de pie/movimiento, promedio diario (sobre días con actividad registrada), objetivos completados (días con objetivo de pie alcanzado / días con actividad), sesiones completadas (`Completed`), sesiones omitidas (`Skipped`), cumplimiento % = completadas / (completadas + omitidas + terminadas antes). Gráficos (LiveCharts2): barras apiladas por día, dona de distribución, línea de tendencia de minutos de pie por día con la línea del objetivo. Todo calculado desde `ActualSeconds` recortados al rango. Botón **Exportar CSV** (SaveFileDialog).

**CSV**: UTF-8 con BOM, separador `;` (Excel en configuración regional es-CL), columnas: Id; Fecha; Actividad; Inicio; Fin; PlanificadoMin; RealMin; PausadoMin; Estado; Motivo; Editado. Horas en local, ISO 8601.

**Historial**: DataGrid por rango de fechas, ordenable; editar (tipo, inicio, fin, estado) en diálogo con validación (fin > inicio, sin solaparse con **ningún** otro segmento, de cualquier jornada); al editar, los PauseInterval se **recortan** al nuevo rango (los que quedan fuera se eliminan), `PausedSeconds` se recalcula como su suma, `ActualSeconds = (Fin − Inicio) − Pausado`, y se marca `IsManuallyEdited`. Eliminar con confirmación. No se puede editar el segmento en curso.

**Configuración**: tema (Sistema/Claro/Oscuro), transición (Confirmación manual/Automática con advertencia de que registra sin confirmar), notificaciones (sonido on/off, volumen, prueba de sonido, recordatorio anticipado, minutos de posponer, avisar fuera de horario), inactividad (on/off, umbral), pausar al bloquear, iniciar con Windows, minimizar a bandeja al cerrar, abrir carpeta de datos/logs.

UI: WPF-UI `FluentWindow` con fondo sólido (**sin Mica/Acrylic**), Segoe UI, iconos `SymbolIcon` de WPF-UI (Fluent System Icons) de forma consistente, tarjetas `CardControl`, animaciones solo las nativas de WPF-UI. Tema automático vía `SystemThemeWatcher`. Navegación completa por teclado (TabIndex lógico, `AutomationProperties.Name` en controles). Atajos: Espacio pausar/reanudar, Ctrl+→ saltar en el dashboard. PerMonitorV2 DPI en el manifest.

## 8. Notificaciones

- Toast (`ToastContentBuilder`) con botones en primer plano: **Ya cambié**, **Posponer** (N min), **+5 min**. La activación se recibe en `ToastNotificationManagerCompat.OnActivated` y se despacha al motor.
- AUMID `StandFlow.App`; el instalador crea el acceso directo del menú Inicio con ese AUMID. En portable, `ToastNotificationManagerCompat` registra el AUMID en HKCU automáticamente.
- Mensajes: "Es momento de trabajar de pie", "Es momento de sentarte", "Camina o estírate durante {N} minutos", "¡Has alcanzado tu objetivo diario de pie!" (una vez por día), recordatorio anticipado "En {N} min te toca …".
- Anti-duplicados: tag = SegmentId + tipo; cada toast nuevo reemplaza al anterior del mismo segmento; como máximo 1 recordatorio anticipado + 1 aviso + 1 re-aviso tras snooze por transición; no se notifica estando en Paused ni fuera del horario/días laborales (salvo opción). Al confirmar desde la app se retiran los toasts pendientes del segmento.
- Sonido: toast silencioso + reproducción propia con `MediaPlayer` (permite volumen) de 3 WAV embebidos y generados para el proyecto (sin assets de terceros).

## 9. Integración con Windows

- **Single instance**: Mutex con nombre `Local\StandFlow.SingleInstance`; la segunda instancia señala un `EventWaitHandle` para que la primera muestre su ventana, y termina.
- **Bandeja** (H.NotifyIcon): icono coloreado según actividad, tooltip "De pie · 12 min restantes"; menú: actividad actual + restante (no clicable), Pausar/Reanudar, Siguiente actividad, Abrir dashboard, Configuración, Salir. Doble clic abre el dashboard.
- Cerrar ventana = ocultar (si MinimizeToTrayOnClose); "Salir": ver "Salir y volver" en §6.
- **Inicio con Windows**: `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` → `"...\StandFlow.exe" --minimized`.
- **Bloqueo/desbloqueo**: `SystemEvents.SessionSwitch`. **Suspensión**: `SystemEvents.PowerModeChanged`. Se desuscriben al cerrar (fugas).
- **Horario laboral**: en un día laboral, si no hay jornada abierta, un único toast por fecha "¿Comenzar jornada?" con botón Comenzar: a la hora de inicio si la app ya corre, o al arrancar la app si arranca dentro del horario (caso típico: el PC se enciende 09:20). No se inicia sola. Objetivo diario alcanzado: un aviso por fecha local.

## 10. Persistencia, logs y errores

- Datos: `%LocalAppData%\StandFlow\standflow.db`; logs: `%LocalAppData%\StandFlow\logs\standflow-.log` (rotación diaria, 14 archivos, 10 MB máx.). **Modo portable**: si existe `portable.txt` junto al exe, todo va a `.\data\`.
- EF Core con migraciones (`Database.Migrate()` al iniciar); backup automático del `.db` antes de aplicar una migración nueva. SQLite en modo WAL.
- Acceso a BD siempre async fuera del hilo de UI.
- Excepciones globales: `DispatcherUnhandledException`, `AppDomain.UnhandledException`, `TaskScheduler.UnobservedTaskException` → log + checkpoint + diálogo amable; la app intenta seguir viva salvo excepciones fatales.
- Sin telemetría, sin llamadas de red (no se referencia nada de red).

## 11. Pruebas (xUnit v3)

Motor con `FakeClock` (pared y monotónico independientes) y `FakeScheduler`:
transiciones del ciclo (con/sin Movement), confirmación manual vs auto, sobretiempo en Awaiting, pausa/reanudación y tiempo real, pausa por inactividad retroactiva, Movement no se pausa por idle/lock, extensión, saltar, cambio manual, reset, fin de jornada, suspensión/reanudación, salto del reloj de pared hacia adelante/atrás sin afectar duraciones, cruce de medianoche, fin automático (aviso a WorkEnd, cierre por 30 min inactivo, cierre a medianoche), salir y volver (mismo día / otro día), recuperación tras crash (< 15 min y > 15 min, cambio de fecha), regla única de cierre de estados, +N en espera, objetivo diario alcanzado una sola vez. Estadísticas: recorte por rango, promedios, cumplimiento, rangos de filtros (semana desde el lunes). Repositorios con SQLite in-memory: migración aplica, CRUD de perfiles con reglas de integrados, edición de historial con validación de solapes. CSV: formato y escapes.

## 12. Distribución

- `build.ps1`: test → `dotnet publish -c Release -r win-x64 --self-contained -p:PublishReadyToRun=true` → `artifacts/StandFlow-{ver}-portable.zip` (con `portable.txt`) → Inno Setup → `artifacts/StandFlow-{ver}-setup.exe`.
- Instalador: per-user (`PrivilegesRequired=lowest`) en `%LocalAppData%\Programs\StandFlow`, accesos directos con AUMID, opción "Iniciar con Windows" marcada, cierra la app si está corriendo (al instalar y desinstalar, vía el Mutex). Desinstalación quita archivos, accesos directos, clave Run y registro AUMID; pregunta si borrar también los datos (por defecto los conserva).
- Icono de la app: diseño propio simple (silueta de escritorio de pie), generado como `.ico` multi-tamaño.
- `README.md` (desarrollo, compilación, pruebas, migraciones, publicación) e `docs/INSTALL.md` (instalar, portable, desinstalar, ubicación de datos, aviso de SmartScreen por no estar firmado).

## 13. Fases (compilar + tests al cerrar cada una; commit por fase)

0. Solución, proyectos, paquetes; verificar restore/compile conjunto.
1. Domain: entidades + TimerEngine + tests del motor.
2. Infrastructure: DbContext, migración inicial, semillas, repos, SystemClock/scheduler, snapshot/recuperación + tests.
3. **MVP** Desktop: host/DI/Serilog, single instance, Dashboard completo, Rutinas, Configuración, bandeja, toasts y sonido básicos, suspensión/bloqueo, tema.
4. Estadísticas + CSV + Historial editable.
5. Inactividad, recordatorio anticipado/snooze completos, aviso de inicio de jornada, inicio con Windows, pulido de accesibilidad.
6. Empaquetado: build.ps1, portable, instalador, README, INSTALL.

## 14. A criterio del constructor
Estructura interna de carpetas por proyecto, nombres de clases fuera de los aquí fijados, estilos XAML concretos, diseño exacto de los WAV y del icono, detalle de diálogos de validación, implementación del anillo y la línea temporal.
