# StandFlow

[English](README.md) · **Español**

Temporizador de escritorio para alternar entre estar de pie y sentado. Aplicación WPF sin conexión (.NET 10) para Windows: perfiles de rutina, recordatorios con notificaciones, bandeja del sistema, estadísticas e historial exportable a CSV. No envía datos a ningún servidor.

## Descarga

Instala StandFlow desde la **[Microsoft Store](https://apps.microsoft.com/detail/9NQ5M09NRLB1)** con un clic. Las actualizaciones llegan por la Store.

También puedes compilarla desde el código fuente ([Desarrollo](#desarrollo)) o generar el ZIP portable y el instalador con `build.ps1` ([Publicación](#publicación)).

## Requisitos

- Windows 10 (build 19041) o superior.
- .NET SDK 10.0.400 o posterior (ver `global.json`; la ejecución de pruebas usa el runner Microsoft.Testing.Platform).
- Opcional, para el instalador: [Inno Setup 6](https://jrsoftware.org/isinfo.php) (`winget install JRSoftware.InnoSetup`).

## Estructura

```
src/StandFlow.Domain          Reglas puras: temporizador, políticas, estadísticas
src/StandFlow.Application     Casos de uso y abstracciones (sesiones, perfiles, historial, exportación)
src/StandFlow.Infrastructure  EF Core + SQLite, migraciones, notificaciones, rutas de datos
src/StandFlow.Desktop         Interfaz WPF (WPF-UI), bandeja, arranque del host (ensamblado StandFlow.exe)
tests/StandFlow.Tests         Pruebas xUnit v3
tools/make-icon.ps1           Genera el icono multi-tamaño
installer/StandFlow.iss       Script de Inno Setup
build.ps1                     Pruebas + publicación + ZIP portable + instalador
```

## Desarrollo

```powershell
dotnet build StandFlow.slnx
dotnet test StandFlow.slnx
dotnet run --project src/StandFlow.Desktop
```

La compilación trata las advertencias como errores (`TreatWarningsAsErrors`).

Argumentos de la aplicación: `--minimized` (inicia en la bandeja) y `--cleanup` (elimina los registros que crea la app, como el inicio automático y el registro de notificaciones; lo usa el desinstalador).

## Idiomas

La aplicación usa el idioma de Windows (inglés, alemán, español, francés o portugués de Brasil); si no está soportado usa inglés. Se puede fijar en Configuración > Apariencia > Idioma (se aplica al reiniciar).

Los textos están en `src/StandFlow.Desktop/Resources/Strings*.resx` (interfaz) y `src/StandFlow.Application/Resources/Messages*.resx` (notificaciones, validaciones y CSV). El archivo sin sufijo es el inglés (idioma neutro); cada idioma tiene su `*.<código>.resx`.

Para agregar un idioma:

1. Copiar `Strings.resx` y `Messages.resx` como `Strings.<código>.resx` y `Messages.<código>.resx`, y traducir los valores con `tools/Set-ResxValues.ps1`.
2. Añadir el código a `LocalizationService` (`SupportedCodes`, `Resolve` y `FormatCulture`) y a `SettingsViewModel.Languages`.
3. Añadir el código a `ResourceParityTests` y a `LocalizedMessagesTests`.

`ResourceParityTests` falla si a un idioma le falta una clave o cambia los placeholders `{n}`.

## Migraciones

La herramienta `dotnet-ef` está fijada en `.config/dotnet-tools.json`:

```powershell
dotnet tool restore
dotnet ef migrations add <Nombre> -p src/StandFlow.Infrastructure -s src/StandFlow.Infrastructure
```

El proyecto usa una `IDesignTimeDbContextFactory` (base `design-time.db` solo para diseño), por lo que no necesita un proyecto de inicio adicional. Con la configuración actual el comando funciona sin pasos extra. Si en algún entorno falla por no encontrar `Microsoft.Windows.SDK.NET.dll` o `WinRT.Runtime.dll`, copiar esas DLL desde el paquete `Microsoft.Windows.SDK.NET.Ref` al `bin` de Infrastructure y repetir el comando con `--no-build`.

La base se migra automáticamente al iniciar la aplicación.

## Publicación

```powershell
./build.ps1                      # versión 1.0.0
./build.ps1 -Version 1.1.0
./build.ps1 -SkipInstaller       # solo ZIP portable
```

Pasos: `dotnet test` (aborta si falla), `dotnet publish` (win-x64, autocontenido, ReadyToRun) en `artifacts/publish`, ZIP `artifacts/StandFlow-{versión}-portable.zip` (incluye `portable.txt`) y, si Inno Setup está instalado, `artifacts/StandFlow-{versión}-setup.exe`. Si falta `ISCC.exe` el script avisa (`winget install JRSoftware.InnoSetup`) y termina igualmente con el ZIP portable. El directorio `artifacts/` no se versiona.

Para regenerar el icono: `./tools/make-icon.ps1` y commitear `src/StandFlow.Desktop/Resources/Assets/standflow.ico`.

## Datos y registros

| Modo | Datos | Base de datos | Logs |
|---|---|---|---|
| Instalado | `%LocalAppData%\StandFlow` | `standflow.db` | `logs\standflow-*.log` |
| Portable (hay `portable.txt` junto al exe) | `data\` junto al exe | `data\standflow.db` | `data\logs\` |

Los logs rotan a diario (14 archivos, 10 MB máx.). Instancia única mediante el Mutex `Local\StandFlow.SingleInstance`; identificador de aplicación (AUMID) `StandFlow.App`.

## Dependencias (Directory.Packages.props)

| Paquete | Versión |
|---|---|
| Microsoft.EntityFrameworkCore.Sqlite / .Design | 10.0.15 |
| Microsoft.Extensions.Hosting / Logging.Abstractions | 10.0.15 |
| Microsoft.Toolkit.Uwp.Notifications | 7.1.3 |
| System.Windows.Extensions | 10.0.15 |
| System.Drawing.Common | 10.0.15 (fijado, ver nota) |
| WPF-UI | 4.3.0 |
| CommunityToolkit.Mvvm | 8.4.2 |
| LiveChartsCore.SkiaSharpView.WPF | 2.2.0 |
| H.NotifyIcon.Wpf | 2.4.1 |
| Serilog.Extensions.Hosting | 10.0.0 |
| Serilog.Sinks.File | 7.0.0 |
| xunit.v3 | 4.0.3 |
| xunit.runner.visualstudio | 3.1.5 |
| Microsoft.NET.Test.Sdk | 18.0.1 |

Notas: `Microsoft.Toolkit.Uwp.Notifications` 7.1.3 arrastra `System.Drawing.Common` 4.7.0 (vulnerabilidad crítica, NU1904); se fija la versión parcheada con pinning transitivo de paquetes centralizados. Las versiones se gestionan de forma central en `Directory.Packages.props`.

## Decisiones clave

El diseño completo (arquitectura, modelo de datos, reglas del temporizador, distribución) está en [docs/superpowers/specs/2026-11-27-standflow-design.md](docs/superpowers/specs/2026-11-27-standflow-design.md); el plan de implementación en `docs/superpowers/plans/`.

Instalación y uso para personas usuarias: [docs/INSTALL.md](docs/INSTALL.md).
