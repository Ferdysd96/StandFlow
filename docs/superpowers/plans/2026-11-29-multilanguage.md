# Multilenguaje (en, de, es, fr, pt-BR) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** La aplicación se muestra en el idioma de Windows (en, de, es, fr o pt-BR), cae a inglés si no está soportado y permite fijar el idioma en Ajustes (se aplica al reiniciar).

**Architecture:** Los textos siguen en `Strings.resx` (Desktop) y `Messages.resx` (Application). El recurso neutro pasa a inglés y cada idioma añade un satélite `*.xx.resx`. Un `LocalizationService` puro (Application) resuelve el idioma; un `LanguageService` (Desktop) fija las culturas del hilo al arrancar, tras leer `UserSettings.Language` de la base de datos. Los textos en español que hoy están escritos a mano en Application (validaciones, CSV, nombres de perfiles) pasan a `Messages.resx`.

**Tech Stack:** .NET 10, WPF + WPF-UI, CommunityToolkit.Mvvm, EF Core + SQLite (migraciones), xUnit v3 con Microsoft.Testing.Platform.

Spec: `docs/superpowers/specs/2026-11-29-multilanguage-design.md`.

## Global Constraints

- Idiomas soportados y códigos exactos: `en`, `de`, `es`, `fr`, `pt-BR`. El ajuste vacío `""` significa automático.
- Automático: idioma de la interfaz de Windows; `pt-*` da `pt-BR`; cualquier otro idioma da `en`.
- El recurso neutro (`Strings.resx`, `Messages.resx`) queda en **inglés**. El español va en `*.es.resx`.
- Los valores en español de las claves que ya existen **no cambian** (las pruebas actuales los comparan literalmente).
- `TreatWarningsAsErrors` está activo: ninguna advertencia nueva.
- Los registros (Serilog) y las excepciones de desarrollador siguen en español.
- Los placeholders `{n}` se conservan idénticos en todos los idiomas.
- Cambio de idioma solo al reiniciar la aplicación (sin cambio en caliente).
- Comandos de prueba: `dotnet test --project tests/StandFlow.Tests --filter-class "<Nombre.Completo.De.Clase>"` y, para todo, `dotnet test StandFlow.slnx`.
- Commits convencionales (`feat`, `fix`, `test`, `docs`, `refactor`, `chore`).

## Prerrequisito: árbol de trabajo

El árbol de trabajo tiene cambios sin commit de otras funcionalidades (`SettingsService.cs`, `SettingsViewModel.cs`, `Strings.resx`, `Strings.cs`, `App.xaml.cs`, `UserSettings.cs`, etc.). Un `git commit -- <rutas>` incluiría esos cambios previos. Antes de la Task 1, esos cambios deben estar confirmados o guardados con `git stash`, o el usuario debe aceptar que los commits de este plan los arrastren.

## File Structure

| Archivo | Responsabilidad |
|---|---|
| `src/StandFlow.Application/Localization/LocalizationService.cs` (nuevo) | Códigos soportados, normalizar ajuste, resolver idioma efectivo, cultura de formatos |
| `src/StandFlow.Application/Profiles/ProfileNames.cs` (nuevo) | Nombre mostrado de los perfiles sembrados |
| `src/StandFlow.Domain/BuiltInProfileIds.cs` (nuevo) | Ids de los perfiles sembrados (los usa también `Seed`) |
| `src/StandFlow.Desktop/Services/LanguageService.cs` (nuevo) | Fija culturas del hilo y el idioma de WPF; recuerda el idioma activo |
| `tools/Set-ResxValues.ps1` (nuevo) | Crea o actualiza claves de un `.resx` desde un JSON |
| `src/StandFlow.Application/Resources/Messages.resx` + `Messages.{es,de,fr,pt-BR}.resx` | Textos de Application |
| `src/StandFlow.Desktop/Resources/Strings.resx` + `Strings.{es,de,fr,pt-BR}.resx` | Textos de la interfaz |
| `tests/StandFlow.Tests/TestCulture.cs` (nuevo) | Cultura por defecto de las pruebas (`es` / `es-CL`) y helper `Use` |
| `tests/StandFlow.Tests/Application/LocalizationServiceTests.cs` (nuevo) | Pruebas del resolvedor |
| `tests/StandFlow.Tests/ResourceParityTests.cs` (nuevo) | Mismas claves y placeholders que el neutro |

---

### Task 1: LocalizationService y cultura de pruebas

**Files:**
- Create: `src/StandFlow.Application/Localization/LocalizationService.cs`
- Create: `tests/StandFlow.Tests/TestCulture.cs`
- Create: `tests/StandFlow.Tests/Application/LocalizationServiceTests.cs`

**Interfaces:**
- Produces:
  - `LocalizationService.Automatic` (`""`), `LocalizationService.Fallback` (`"en"`), `LocalizationService.SupportedCodes` (`IReadOnlyList<string>`)
  - `static string Normalize(string? setting)`
  - `static string Resolve(string? setting, CultureInfo osUiCulture)`
  - `static CultureInfo FormatCulture(string code, CultureInfo osFormatCulture)`
  - `TestCulture.Use(string ui, string format)` devuelve `IDisposable`

- [ ] **Step 1: Escribir la cultura por defecto de las pruebas**

`tests/StandFlow.Tests/TestCulture.cs`:

```csharp
#pragma warning disable CA2255 // Las pruebas son un ejecutable: el inicializador de módulo es intencional.
using System.Globalization;
using System.Runtime.CompilerServices;

namespace StandFlow.Tests;

/// <summary>
/// Las pruebas existentes comparan textos en español (es-CL): se fija esa cultura por defecto para todos los hilos.
/// Las pruebas de otros idiomas usan <see cref="Use"/>.
/// </summary>
internal static class TestCulture
{
    [ModuleInitializer]
    internal static void Init()
    {
        var ui = CultureInfo.GetCultureInfo("es");
        var format = CultureInfo.GetCultureInfo("es-CL");
        CultureInfo.DefaultThreadCurrentUICulture = ui;
        CultureInfo.DefaultThreadCurrentCulture = format;
        CultureInfo.CurrentUICulture = ui;
        CultureInfo.CurrentCulture = format;
    }

    /// <summary>Cambia la cultura del contexto actual hasta liberar el resultado (usar con <c>using var _ = ...</c>).</summary>
    public static IDisposable Use(string ui, string format)
    {
        var restore = new Restore(CultureInfo.CurrentUICulture, CultureInfo.CurrentCulture);
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(ui);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(format);
        return restore;
    }

    private sealed class Restore(CultureInfo ui, CultureInfo format) : IDisposable
    {
        public void Dispose()
        {
            CultureInfo.CurrentUICulture = ui;
            CultureInfo.CurrentCulture = format;
        }
    }
}
```

- [ ] **Step 2: Escribir las pruebas que fallan**

`tests/StandFlow.Tests/Application/LocalizationServiceTests.cs`:

```csharp
using System.Globalization;
using StandFlow.Application.Localization;

namespace StandFlow.Tests.Application;

public class LocalizationServiceTests
{
    private static CultureInfo C(string name) => CultureInfo.GetCultureInfo(name);

    [Theory]
    [InlineData("en-US", "en")]
    [InlineData("en-GB", "en")]
    [InlineData("de-AT", "de")]
    [InlineData("es-CL", "es")]
    [InlineData("es-ES", "es")]
    [InlineData("fr-CA", "fr")]
    [InlineData("pt-BR", "pt-BR")]
    [InlineData("pt-PT", "pt-BR")]
    [InlineData("ja-JP", "en")]
    [InlineData("", "en")]
    public void Automatic_follows_windows_ui_language(string os, string expected) =>
        Assert.Equal(expected, LocalizationService.Resolve("", C(os)));

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("es")]
    [InlineData("fr")]
    [InlineData("pt-BR")]
    public void Manual_setting_wins_over_windows(string code) =>
        Assert.Equal(code, LocalizationService.Resolve(code, C("ja-JP")));

    [Fact]
    public void Invalid_setting_is_treated_as_automatic() =>
        Assert.Equal("de", LocalizationService.Resolve("xx", C("de-DE")));

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("  ", "")]
    [InlineData("xx", "")]
    [InlineData("pt-br", "pt-BR")]
    [InlineData("DE", "de")]
    [InlineData(" fr ", "fr")]
    public void Normalize_returns_supported_code_or_automatic(string? input, string expected) =>
        Assert.Equal(expected, LocalizationService.Normalize(input));

    [Theory]
    [InlineData("es", "es-CL", "es-CL")]
    [InlineData("es", "en-US", "es-ES")]
    [InlineData("pt-BR", "pt-PT", "pt-PT")]
    [InlineData("en", "", "en-US")]
    [InlineData("de", "de", "de-DE")]
    [InlineData("fr", "fr-CH", "fr-CH")]
    public void Format_culture_keeps_windows_region_only_when_language_matches(string code, string os, string expected) =>
        Assert.Equal(expected, LocalizationService.FormatCulture(code, C(os)).Name);

    [Fact]
    public void Supported_codes_are_the_five_languages() =>
        Assert.Equal(["en", "de", "es", "fr", "pt-BR"], LocalizationService.SupportedCodes);
}
```

- [ ] **Step 3: Ejecutar y ver el fallo**

Run: `dotnet test --project tests/StandFlow.Tests --filter-class "StandFlow.Tests.Application.LocalizationServiceTests"`
Expected: error de compilación `The type or namespace name 'Localization' does not exist`.

- [ ] **Step 4: Implementar**

`src/StandFlow.Application/Localization/LocalizationService.cs`:

```csharp
using System.Globalization;

namespace StandFlow.Application.Localization;

/// <summary>Idiomas soportados y resolución del idioma efectivo: ajuste del usuario, idioma de Windows o inglés.</summary>
public static class LocalizationService
{
    /// <summary>Valor del ajuste para "idioma de Windows".</summary>
    public const string Automatic = "";

    /// <summary>Idioma cuando el de Windows no está soportado.</summary>
    public const string Fallback = "en";

    public static IReadOnlyList<string> SupportedCodes { get; } = ["en", "de", "es", "fr", "pt-BR"];

    /// <summary>Un código soportado (sin distinguir mayúsculas) o <see cref="Automatic"/> si el valor no es válido.</summary>
    public static string Normalize(string? setting)
    {
        var value = (setting ?? "").Trim();
        return SupportedCodes.FirstOrDefault(c => string.Equals(c, value, StringComparison.OrdinalIgnoreCase))
            ?? Automatic;
    }

    /// <summary>Código de idioma efectivo para el ajuste guardado y el idioma de la interfaz de Windows.</summary>
    public static string Resolve(string? setting, CultureInfo osUiCulture)
    {
        var normalized = Normalize(setting);
        if (normalized.Length > 0) return normalized;
        return osUiCulture.TwoLetterISOLanguageName switch
        {
            "en" => "en",
            "de" => "de",
            "es" => "es",
            "fr" => "fr",
            "pt" => "pt-BR",
            _ => Fallback,
        };
    }

    /// <summary>
    /// Cultura de formatos (fechas, números, separador de listas): la región de Windows si su idioma coincide con
    /// el de la aplicación; si no, la cultura por defecto del idioma.
    /// </summary>
    public static CultureInfo FormatCulture(string code, CultureInfo osFormatCulture)
    {
        var language = code == "pt-BR" ? "pt" : code;
        if (!osFormatCulture.IsNeutralCulture
            && string.Equals(osFormatCulture.TwoLetterISOLanguageName, language, StringComparison.OrdinalIgnoreCase))
            return osFormatCulture;

        return CultureInfo.GetCultureInfo(code switch
        {
            "de" => "de-DE",
            "es" => "es-ES",
            "fr" => "fr-FR",
            "pt-BR" => "pt-BR",
            _ => "en-US",
        });
    }
}
```

- [ ] **Step 5: Ejecutar y ver que pasa**

Run: `dotnet test --project tests/StandFlow.Tests --filter-class "StandFlow.Tests.Application.LocalizationServiceTests"`
Expected: `Passed!`, 0 fallos.

- [ ] **Step 6: Confirmar que el resto de pruebas sigue verde**

Run: `dotnet test StandFlow.slnx`
Expected: `Passed!`. Si falla CA2255, confirma que la línea `#pragma warning disable CA2255` es la primera de `TestCulture.cs`.

- [ ] **Step 7: Commit**

```bash
git add src/StandFlow.Application/Localization/LocalizationService.cs tests/StandFlow.Tests/TestCulture.cs tests/StandFlow.Tests/Application/LocalizationServiceTests.cs
git commit -m "feat(application): resolucion del idioma efectivo (LocalizationService)"
```

---

### Task 2: Textos de Application a recursos y CSV según la cultura

**Files:**
- Create: `tools/Set-ResxValues.ps1`
- Modify: `src/StandFlow.Application/Resources/Messages.resx` (claves nuevas, valores en español)
- Modify: `src/StandFlow.Application/Resources/Messages.cs`
- Modify: `src/StandFlow.Application/Settings/SettingsService.cs:45,117-132`
- Modify: `src/StandFlow.Application/Profiles/ProfileService.cs`
- Modify: `src/StandFlow.Application/Export/CsvExporter.cs`
- Modify: `tests/StandFlow.Tests/Application/CsvExporterTests.cs`

**Interfaces:**
- Consumes: nada de tareas previas.
- Produces:
  - `Messages.Format(string template, params object[] args)` (internal, usa `CultureInfo.CurrentCulture`)
  - Claves nuevas de `Messages` (todas `internal static string`): `SettingsVolumeRange`, `SettingsEarlyReminderRange`, `SettingsSnoozeRange`, `SettingsIdleRange`, `SettingsStandingGoalRange`, `SettingsMovementGoalRange`, `SettingsInvalidTransition`, `SettingsInvalidTheme`, `SettingsInvalidHours`, `SettingsNoWorkDays`, `SettingsNameTooLongFormat`, `ProfileActiveSettingsMissing`, `ProfileActiveMissing`, `ProfileNotFound`, `ProfileBuiltInReadOnly`, `ProfileCannotDeleteActive`, `ProfileNameLengthFormat`, `ProfileNameDuplicate`, `ProfileDurationRangeFormat`, `ProfileCopySuffix`, `ProfileCopySuffixNumberedFormat`, `ProfileNameBeginner`, `ProfileNameBalanced`, `ProfileNameModerate`, `ProfileNameCustom`, `CsvColumns`, `CsvYes`, `CsvNo`, `CsvStatusCompleted`, `CsvStatusEndedEarly`, `CsvStatusSkipped`, `CsvStatusInterrupted`, `CsvStatusInProgress`, `CsvReasonPlannedTransition`, `CsvReasonAutoTransition`, `CsvReasonSkip`, `CsvReasonManualSwitch`, `CsvReasonReset`, `CsvReasonDayEnded`, `CsvReasonDayAutoEnded`, `CsvReasonRecoveredAfterCrash`
  - `tools/Set-ResxValues.ps1 -Path <resx> -Json <json>`

- [ ] **Step 1: Escribir la herramienta para editar `.resx`**

`tools/Set-ResxValues.ps1`:

```powershell
<#
.SYNOPSIS
  Crea o actualiza claves de un .resx a partir de un JSON { "Clave": "Valor", ... }.
  Conserva el orden de las claves existentes; las nuevas se agregan al final.
.EXAMPLE
  ./tools/Set-ResxValues.ps1 -Path src/StandFlow.Application/Resources/Messages.resx -Json ./values.json
#>
param(
    [Parameter(Mandatory)][string]$Path,
    [Parameter(Mandatory)][string]$Json
)
$ErrorActionPreference = 'Stop'

$resx = (Resolve-Path $Path).Path
$values = Get-Content -Raw -Encoding UTF8 (Resolve-Path $Json).Path | ConvertFrom-Json

$doc = New-Object System.Xml.XmlDocument
$doc.PreserveWhitespace = $false
$doc.Load($resx)
$root = $doc.DocumentElement

foreach ($property in $values.PSObject.Properties) {
    $node = $root.SelectSingleNode("data[@name='$($property.Name)']")
    if ($null -eq $node) {
        $node = $doc.CreateElement('data')
        $node.SetAttribute('name', $property.Name)
        $space = $doc.CreateAttribute('xml', 'space', 'http://www.w3.org/XML/1998/namespace')
        $space.Value = 'preserve'
        [void]$node.Attributes.Append($space)
        [void]$node.AppendChild($doc.CreateElement('value'))
        [void]$root.AppendChild($node)
    }
    $node.SelectSingleNode('value').InnerText = [string]$property.Value
}

$settings = New-Object System.Xml.XmlWriterSettings
$settings.Indent = $true
$settings.IndentChars = '  '
$settings.Encoding = New-Object System.Text.UTF8Encoding($false)
$writer = [System.Xml.XmlWriter]::Create($resx, $settings)
try { $doc.Save($writer) } finally { $writer.Dispose() }
Write-Host "OK: $($values.PSObject.Properties.Count) clave(s) en $resx"
```

- [ ] **Step 2: Agregar las claves nuevas a `Messages.resx` (valores en español)**

Crear `values-messages.json` en la raíz del repositorio (archivo temporal; no se commitea). Los espacios iniciales de `ProfileCopySuffix*` son parte del valor:

```json
{
  "SettingsVolumeRange": "El volumen debe estar entre 0 y 100.",
  "SettingsEarlyReminderRange": "El recordatorio anticipado debe estar entre 0 y 10 minutos.",
  "SettingsSnoozeRange": "El tiempo de posponer debe estar entre 1 y 60 minutos.",
  "SettingsIdleRange": "El umbral de inactividad debe estar entre 1 y 60 minutos.",
  "SettingsStandingGoalRange": "El objetivo de tiempo de pie debe estar entre 0 y 600 minutos.",
  "SettingsMovementGoalRange": "El objetivo de movimiento debe estar entre 0 y 600 minutos.",
  "SettingsInvalidTransition": "El modo de transición no es válido.",
  "SettingsInvalidTheme": "El tema no es válido.",
  "SettingsInvalidHours": "La hora de fin de jornada debe ser posterior a la de inicio.",
  "SettingsNoWorkDays": "Selecciona al menos un día laboral.",
  "SettingsNameTooLongFormat": "El nombre para el saludo no puede tener más de {0} caracteres.",
  "ProfileActiveSettingsMissing": "El perfil activo no existe.",
  "ProfileActiveMissing": "El perfil activo ya no existe.",
  "ProfileNotFound": "El perfil no existe.",
  "ProfileBuiltInReadOnly": "Los perfiles integrados no se pueden modificar; duplícalo para personalizarlo.",
  "ProfileCannotDeleteActive": "No puedes eliminar el perfil activo.",
  "ProfileNameLengthFormat": "El nombre debe tener entre 1 y {0} caracteres.",
  "ProfileNameDuplicate": "Ya existe un perfil con ese nombre.",
  "ProfileDurationRangeFormat": "La duración de «{0}» debe estar entre {1} y {2} minutos.",
  "ProfileCopySuffix": " (copia)",
  "ProfileCopySuffixNumberedFormat": " (copia {0})",
  "ProfileNameBeginner": "Principiante",
  "ProfileNameBalanced": "Equilibrado",
  "ProfileNameModerate": "Moderado",
  "ProfileNameCustom": "Personalizado",
  "CsvColumns": "Id|Fecha|Actividad|Inicio|Fin|PlanificadoMin|RealMin|PausadoMin|Estado|Motivo|Editado",
  "CsvYes": "Sí",
  "CsvNo": "No",
  "CsvStatusCompleted": "Completada",
  "CsvStatusEndedEarly": "Terminada antes",
  "CsvStatusSkipped": "Omitida",
  "CsvStatusInterrupted": "Interrumpida",
  "CsvStatusInProgress": "En curso",
  "CsvReasonPlannedTransition": "Transición planificada",
  "CsvReasonAutoTransition": "Transición automática",
  "CsvReasonSkip": "Saltada",
  "CsvReasonManualSwitch": "Cambio manual",
  "CsvReasonReset": "Reinicio",
  "CsvReasonDayEnded": "Fin de jornada",
  "CsvReasonDayAutoEnded": "Fin automático",
  "CsvReasonRecoveredAfterCrash": "Recuperación"
}
```

Run: `powershell -File tools/Set-ResxValues.ps1 -Path src/StandFlow.Application/Resources/Messages.resx -Json values-messages.json`
Expected: `OK: 41 clave(s) en ...Messages.resx`. Verificar con `git diff --stat src/StandFlow.Application/Resources/Messages.resx` que solo se agregaron líneas (si el archivo se reindentó por completo, revisar el diff antes de seguir).

- [ ] **Step 3: Escribir las pruebas que fallan (CSV)**

En `tests/StandFlow.Tests/Application/CsvExporterTests.cs`, cambiar la prueba de escape para usar el nuevo método con separador y añadir las pruebas de cultura. Reemplazar `Csv_escapes_quotes` por:

```csharp
    [Fact]
    public void Csv_escapes_quotes()
    {
        var method = typeof(CsvExporter).GetMethod("Escape", BindingFlags.NonPublic | BindingFlags.Static)!;

        Assert.Equal("\"a;b\"", method.Invoke(null, ["a;b", ";"]));
        Assert.Equal("\"di \"\"hola\"\"\"", method.Invoke(null, ["di \"hola\"", ";"]));
        Assert.Equal("\"l1\r\nl2\"", method.Invoke(null, ["l1\r\nl2", ";"]));
        Assert.Equal("plano", method.Invoke(null, ["plano", ";"]));
        Assert.Equal("\"a,b\"", method.Invoke(null, ["a,b", ","]));
        Assert.Equal("a;b", method.Invoke(null, ["a;b", ","]));
    }

    [Fact]
    public async Task Csv_uses_list_separator_and_decimals_of_the_format_culture()
    {
        using var _ = TestCulture.Use("es", "en-US");

        var lines = Lines(await Export(Seg()));

        Assert.Equal("Id,Fecha,Actividad,Inicio,Fin,PlanificadoMin,RealMin,PausadoMin,Estado,Motivo,Editado", lines[0]);
        Assert.Equal(
            "11111111-1111-1111-1111-111111111111,2026-11-30,Sentado,2026-11-30T10:00:00,2026-11-30T11:00:00,60.0,45.5,14.5,Completada,Transición planificada,No",
            lines[1]);
    }
```

Agregar `using StandFlow.Tests;` no hace falta (mismo ensamblado, espacio `StandFlow.Tests`; la clase de pruebas está en `StandFlow.Tests.Application`, que ya ve `StandFlow.Tests`).

Run: `dotnet test --project tests/StandFlow.Tests --filter-class "StandFlow.Tests.Application.CsvExporterTests"`
Expected: FAIL (`Escape` no admite 2 argumentos y el separador sigue siendo `;`).

- [ ] **Step 4: Actualizar `Messages.cs`**

Agregar `using System.Globalization;` (ya está) y, tras la propiedad `ActivityMovement`, añadir las propiedades y `Format`:

```csharp
    public static string SettingsVolumeRange => Get(nameof(SettingsVolumeRange));
    public static string SettingsEarlyReminderRange => Get(nameof(SettingsEarlyReminderRange));
    public static string SettingsSnoozeRange => Get(nameof(SettingsSnoozeRange));
    public static string SettingsIdleRange => Get(nameof(SettingsIdleRange));
    public static string SettingsStandingGoalRange => Get(nameof(SettingsStandingGoalRange));
    public static string SettingsMovementGoalRange => Get(nameof(SettingsMovementGoalRange));
    public static string SettingsInvalidTransition => Get(nameof(SettingsInvalidTransition));
    public static string SettingsInvalidTheme => Get(nameof(SettingsInvalidTheme));
    public static string SettingsInvalidHours => Get(nameof(SettingsInvalidHours));
    public static string SettingsNoWorkDays => Get(nameof(SettingsNoWorkDays));
    public static string SettingsNameTooLongFormat => Get(nameof(SettingsNameTooLongFormat));
    public static string ProfileActiveSettingsMissing => Get(nameof(ProfileActiveSettingsMissing));
    public static string ProfileActiveMissing => Get(nameof(ProfileActiveMissing));
    public static string ProfileNotFound => Get(nameof(ProfileNotFound));
    public static string ProfileBuiltInReadOnly => Get(nameof(ProfileBuiltInReadOnly));
    public static string ProfileCannotDeleteActive => Get(nameof(ProfileCannotDeleteActive));
    public static string ProfileNameLengthFormat => Get(nameof(ProfileNameLengthFormat));
    public static string ProfileNameDuplicate => Get(nameof(ProfileNameDuplicate));
    public static string ProfileDurationRangeFormat => Get(nameof(ProfileDurationRangeFormat));
    public static string ProfileCopySuffix => Get(nameof(ProfileCopySuffix));
    public static string ProfileCopySuffixNumberedFormat => Get(nameof(ProfileCopySuffixNumberedFormat));
    public static string ProfileNameBeginner => Get(nameof(ProfileNameBeginner));
    public static string ProfileNameBalanced => Get(nameof(ProfileNameBalanced));
    public static string ProfileNameModerate => Get(nameof(ProfileNameModerate));
    public static string ProfileNameCustom => Get(nameof(ProfileNameCustom));
    public static string CsvColumns => Get(nameof(CsvColumns));
    public static string CsvYes => Get(nameof(CsvYes));
    public static string CsvNo => Get(nameof(CsvNo));
    public static string CsvStatusCompleted => Get(nameof(CsvStatusCompleted));
    public static string CsvStatusEndedEarly => Get(nameof(CsvStatusEndedEarly));
    public static string CsvStatusSkipped => Get(nameof(CsvStatusSkipped));
    public static string CsvStatusInterrupted => Get(nameof(CsvStatusInterrupted));
    public static string CsvStatusInProgress => Get(nameof(CsvStatusInProgress));
    public static string CsvReasonPlannedTransition => Get(nameof(CsvReasonPlannedTransition));
    public static string CsvReasonAutoTransition => Get(nameof(CsvReasonAutoTransition));
    public static string CsvReasonSkip => Get(nameof(CsvReasonSkip));
    public static string CsvReasonManualSwitch => Get(nameof(CsvReasonManualSwitch));
    public static string CsvReasonReset => Get(nameof(CsvReasonReset));
    public static string CsvReasonDayEnded => Get(nameof(CsvReasonDayEnded));
    public static string CsvReasonDayAutoEnded => Get(nameof(CsvReasonDayAutoEnded));
    public static string CsvReasonRecoveredAfterCrash => Get(nameof(CsvReasonRecoveredAfterCrash));

    /// <summary>Da formato con la cultura de formatos actual (los números salen como los espera el usuario).</summary>
    public static string Format(string template, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, template, args);
```

- [ ] **Step 5: Actualizar `SettingsService.cs`**

Línea 45: `?? throw new ValidationException("El perfil activo no existe.");` pasa a:

```csharp
                ?? throw new ValidationException(Messages.ProfileActiveSettingsMissing);
```

Reemplazar el método `Validate` completo por:

```csharp
    private static void Validate(UserSettings s)
    {
        var errors = new List<string>();
        if (s.SoundVolume is < 0 or > 100) errors.Add(Messages.SettingsVolumeRange);
        if (s.EarlyReminderMinutes is < 0 or > 10) errors.Add(Messages.SettingsEarlyReminderRange);
        if (s.SnoozeMinutes is < 1 or > 60) errors.Add(Messages.SettingsSnoozeRange);
        if (s.IdleThresholdMinutes is < 1 or > 60) errors.Add(Messages.SettingsIdleRange);
        if (s.DailyStandingGoalMinutes is < 0 or > 600) errors.Add(Messages.SettingsStandingGoalRange);
        if (s.DailyMovementGoalMinutes is < 0 or > 600) errors.Add(Messages.SettingsMovementGoalRange);
        if (!Enum.IsDefined(s.TransitionMode)) errors.Add(Messages.SettingsInvalidTransition);
        if (!Enum.IsDefined(s.Theme)) errors.Add(Messages.SettingsInvalidTheme);
        if (s.WorkEnd <= s.WorkStart) errors.Add(Messages.SettingsInvalidHours);
        if (s.WorkDays == DayOfWeekFlags.None) errors.Add(Messages.SettingsNoWorkDays);
        if (s.DisplayName.Trim().Length > GreetingName.MaxLength)
            errors.Add(Messages.Format(Messages.SettingsNameTooLongFormat, GreetingName.MaxLength));
        if (errors.Count > 0) throw new ValidationException(errors);
    }
```

Agregar `using StandFlow.Application.Resources;` al inicio del archivo.

- [ ] **Step 6: Actualizar `ProfileService.cs`**

Agregar `using StandFlow.Application.Resources;`. Eliminar la constante `BuiltInMessage` y aplicar estos reemplazos:

- `?? throw new ValidationException("El perfil activo ya no existe.");` → `?? throw new ValidationException(Messages.ProfileActiveMissing);`
- Todas las apariciones de `new ValidationException("El perfil no existe.")` → `new ValidationException(Messages.ProfileNotFound)`
- `new ValidationException(BuiltInMessage)` (2 lugares) → `new ValidationException(Messages.ProfileBuiltInReadOnly)`
- `throw new ValidationException("No puedes eliminar el perfil activo.");` → `throw new ValidationException(Messages.ProfileCannotDeleteActive);`

Reemplazar `NextCopyName`, `Validate` y `CheckRange` por:

```csharp
    private static string NextCopyName(string baseName, IReadOnlyList<RoutineProfile> all)
    {
        for (int n = 1; ; n++)
        {
            string suffix = n == 1
                ? Messages.ProfileCopySuffix
                : Messages.Format(Messages.ProfileCopySuffixNumberedFormat, n);
            string trimmed = baseName.Length + suffix.Length > MaxNameLength
                ? baseName[..(MaxNameLength - suffix.Length)].TrimEnd()
                : baseName;
            string candidate = trimmed + suffix;
            if (!all.Any(p => NameMatches(p, candidate)))
                return candidate;
        }
    }

    /// <summary>El nombre coincide con el guardado o con el que se muestra (perfiles sembrados traducidos).</summary>
    private static bool NameMatches(RoutineProfile p, string name) =>
        string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)
        || string.Equals(ProfileNames.Display(p), name, StringComparison.OrdinalIgnoreCase);

    private static void Validate(RoutineProfile p, IReadOnlyList<RoutineProfile> all)
    {
        var errors = new List<string>();
        if (p.Name.Length is < 1 or > MaxNameLength)
            errors.Add(Messages.Format(Messages.ProfileNameLengthFormat, MaxNameLength));
        else if (all.Any(o => o.Id != p.Id && NameMatches(o, p.Name)))
            errors.Add(Messages.ProfileNameDuplicate);

        CheckRange(errors, Messages.ActivitySitting, p.SittingMinutes);
        CheckRange(errors, Messages.ActivityStanding, p.StandingMinutes);
        if (p.MovementEnabled) CheckRange(errors, Messages.ActivityMovement, p.MovementMinutes);

        if (errors.Count > 0) throw new ValidationException(errors);
    }

    private static void CheckRange(List<string> errors, string label, int minutes)
    {
        if (minutes is < MinMinutes or > MaxMinutes)
            errors.Add(Messages.Format(Messages.ProfileDurationRangeFormat, label, MinMinutes, MaxMinutes));
    }
```

En `DuplicateAsync`, cambiar `Name = NextCopyName(source.Name, all),` por `Name = NextCopyName(ProfileNames.Display(source), all),`. `ProfileNames` se crea en la Task 3: para que esta tarea compile, en este paso crear el stub provisional `src/StandFlow.Application/Profiles/ProfileNames.cs`:

```csharp
using StandFlow.Domain.Entities;

namespace StandFlow.Application.Profiles;

/// <summary>Nombre mostrado de los perfiles (la Task 3 traduce los sembrados).</summary>
public static class ProfileNames
{
    public static string Display(RoutineProfile profile) => profile.Name;
}
```

- [ ] **Step 7: Actualizar `CsvExporter.cs`**

Reemplazar el archivo completo por:

```csharp
using System.Globalization;
using System.Text;
using StandFlow.Application.Resources;
using StandFlow.Domain;
using StandFlow.Domain.Statistics;

namespace StandFlow.Application.Export;

/// <summary>
/// Exporta segmentos a CSV: UTF-8 con BOM y CRLF. Los textos van en el idioma activo y el separador de campos y
/// los decimales siguen la cultura de formatos (Excel abre bien el archivo en la región del usuario).
/// </summary>
public static class CsvExporter
{
    public static async Task WriteAsync(Stream output, IEnumerable<SegmentRecord> segs, TimeZoneInfo zone)
    {
        var culture = CultureInfo.CurrentCulture;
        var separator = culture.TextInfo.ListSeparator;
        var sb = new StringBuilder();
        sb.Append(string.Join(separator, Messages.CsvColumns.Split('|'))).Append("\r\n");
        foreach (var s in segs)
        {
            var start = TimeZoneInfo.ConvertTime(s.StartUtc, zone);
            var end = TimeZoneInfo.ConvertTime(s.EndUtc, zone);
            var fields = new[]
            {
                s.Id.ToString("D"),
                start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                s.Type switch
                {
                    ActivityType.Sitting => Messages.ActivitySitting,
                    ActivityType.Standing => Messages.ActivityStanding,
                    _ => Messages.ActivityMovement,
                },
                start.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture),
                end.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture),
                Minutes(s.PlannedSeconds, culture),
                Minutes(s.ActualSeconds, culture),
                Minutes(s.PausedSeconds, culture),
                StatusText(s.Status),
                ReasonText(s.EndReason),
                s.IsManuallyEdited ? Messages.CsvYes : Messages.CsvNo,
            };
            sb.Append(string.Join(separator, fields.Select(f => Escape(f, separator)))).Append("\r\n");
        }

        var bytes = new UTF8Encoding(false).GetBytes(sb.ToString());
        await output.WriteAsync(Encoding.UTF8.GetPreamble());
        await output.WriteAsync(bytes);
        await output.FlushAsync();
    }

    private static string Minutes(int seconds, CultureInfo culture) => (seconds / 60.0).ToString("F1", culture);

    private static string StatusText(SegmentStatus s) => s switch
    {
        SegmentStatus.Completed => Messages.CsvStatusCompleted,
        SegmentStatus.EndedEarly => Messages.CsvStatusEndedEarly,
        SegmentStatus.Skipped => Messages.CsvStatusSkipped,
        SegmentStatus.Interrupted => Messages.CsvStatusInterrupted,
        _ => Messages.CsvStatusInProgress,
    };

    private static string ReasonText(EndReason? r) => r switch
    {
        EndReason.PlannedTransition => Messages.CsvReasonPlannedTransition,
        EndReason.AutoTransition => Messages.CsvReasonAutoTransition,
        EndReason.Skip => Messages.CsvReasonSkip,
        EndReason.ManualSwitch => Messages.CsvReasonManualSwitch,
        EndReason.Reset => Messages.CsvReasonReset,
        EndReason.DayEnded => Messages.CsvReasonDayEnded,
        EndReason.DayAutoEnded => Messages.CsvReasonDayAutoEnded,
        EndReason.RecoveredAfterCrash => Messages.CsvReasonRecoveredAfterCrash,
        _ => "",
    };

    private static string Escape(string v, string separator) =>
        v.Contains(separator, StringComparison.Ordinal) || v.AsSpan().IndexOfAny("\"\r\n") >= 0
            ? "\"" + v.Replace("\"", "\"\"") + "\""
            : v;
}
```

- [ ] **Step 8: Ejecutar las pruebas**

Run: `dotnet test StandFlow.slnx`
Expected: `Passed!` (incluye `CsvExporterTests`, `ProfileServiceTests`, `SettingsServiceTests` con los textos en español, que siguen siendo los del recurso neutro).

- [ ] **Step 9: Commit**

```bash
git add tools/Set-ResxValues.ps1 src/StandFlow.Application/Resources/Messages.resx src/StandFlow.Application/Resources/Messages.cs src/StandFlow.Application/Settings/SettingsService.cs src/StandFlow.Application/Profiles/ProfileService.cs src/StandFlow.Application/Profiles/ProfileNames.cs src/StandFlow.Application/Export/CsvExporter.cs tests/StandFlow.Tests/Application/CsvExporterTests.cs
git commit -m "refactor(application): textos de validacion, perfiles y CSV a recursos; CSV segun cultura"
```

(No commitear `values-messages.json`: borrarlo al terminar la tarea.)

---

### Task 3: Nombres de los perfiles predefinidos

**Files:**
- Create: `src/StandFlow.Domain/BuiltInProfileIds.cs`
- Modify: `src/StandFlow.Infrastructure/Persistence/Seed.cs`
- Modify: `src/StandFlow.Application/Profiles/ProfileNames.cs` (reemplaza el stub)
- Modify: `src/StandFlow.Desktop/ViewModels/ProfileItem.cs:10`
- Modify: `src/StandFlow.Desktop/ViewModels/DashboardViewModel.cs:173`
- Modify: `src/StandFlow.Desktop/ViewModels/RoutinesViewModel.cs:153`
- Test: `tests/StandFlow.Tests/Application/ProfileNamesTests.cs`

**Interfaces:**
- Consumes: `Messages.ProfileNameBeginner|Balanced|Moderate|Custom` (Task 2).
- Produces: `BuiltInProfileIds.Beginner|Balanced|Moderate|Custom` (`Guid`), `ProfileNames.Display(RoutineProfile)` (`string`).

- [ ] **Step 1: Escribir las pruebas**

`tests/StandFlow.Tests/Application/ProfileNamesTests.cs`:

```csharp
using StandFlow.Application.Profiles;
using StandFlow.Domain;
using StandFlow.Domain.Entities;

namespace StandFlow.Tests.Application;

public class ProfileNamesTests
{
    private static RoutineProfile P(Guid id, string name) => new() { Id = id, Name = name };

    [Fact]
    public void Seeded_profile_shows_its_name_in_the_ui_language()
    {
        Assert.Equal("Principiante", ProfileNames.Display(P(BuiltInProfileIds.Beginner, "Principiante")));
        Assert.Equal("Equilibrado", ProfileNames.Display(P(BuiltInProfileIds.Balanced, "Equilibrado")));
        Assert.Equal("Moderado", ProfileNames.Display(P(BuiltInProfileIds.Moderate, "Moderado")));
        Assert.Equal("Personalizado", ProfileNames.Display(P(BuiltInProfileIds.Custom, "Personalizado")));
    }

    [Fact]
    public void Renamed_seeded_profile_keeps_the_name_the_user_chose() =>
        Assert.Equal("Mi rutina", ProfileNames.Display(P(BuiltInProfileIds.Custom, "Mi rutina")));

    [Fact]
    public void User_profile_with_a_seeded_name_is_not_translated() =>
        Assert.Equal("Moderado", ProfileNames.Display(P(Guid.NewGuid(), "Moderado")));
}
```

Run: `dotnet test --project tests/StandFlow.Tests --filter-class "StandFlow.Tests.Application.ProfileNamesTests"`
Expected: error de compilación (`BuiltInProfileIds` no existe).

- [ ] **Step 2: Ids en Domain y alias en `Seed`**

`src/StandFlow.Domain/BuiltInProfileIds.cs`:

```csharp
namespace StandFlow.Domain;

/// <summary>Ids de los perfiles que siembra la base de datos (los usa <c>Seed</c> de Infrastructure).</summary>
public static class BuiltInProfileIds
{
    public static readonly Guid Beginner = new("a1b2c3d4-0001-4000-8000-000000000001");
    public static readonly Guid Balanced = new("a1b2c3d4-0002-4000-8000-000000000002");
    public static readonly Guid Moderate = new("a1b2c3d4-0003-4000-8000-000000000003");
    public static readonly Guid Custom = new("a1b2c3d4-0004-4000-8000-000000000004");
}
```

`src/StandFlow.Infrastructure/Persistence/Seed.cs`:

```csharp
using StandFlow.Domain;

namespace StandFlow.Infrastructure.Persistence;

public static class Seed
{
    public static readonly Guid BeginnerId = BuiltInProfileIds.Beginner;
    public static readonly Guid BalancedId = BuiltInProfileIds.Balanced;
    public static readonly Guid ModerateId = BuiltInProfileIds.Moderate;
    public static readonly Guid CustomId = BuiltInProfileIds.Custom;
}
```

- [ ] **Step 3: Implementar `ProfileNames`**

`src/StandFlow.Application/Profiles/ProfileNames.cs` (reemplaza el stub):

```csharp
using StandFlow.Application.Resources;
using StandFlow.Domain;
using StandFlow.Domain.Entities;

namespace StandFlow.Application.Profiles;

/// <summary>
/// Nombre mostrado de un perfil. La base siembra los 4 perfiles en español: se traducen por id solo mientras
/// conserven ese nombre; si el usuario renombró uno, se respeta su nombre. Los perfiles del usuario no se tocan.
/// </summary>
public static class ProfileNames
{
    private sealed record Seeded(Guid Id, string OriginalName, Func<string> Localized);

    private static readonly Seeded[] Known =
    [
        new(BuiltInProfileIds.Beginner, "Principiante", () => Messages.ProfileNameBeginner),
        new(BuiltInProfileIds.Balanced, "Equilibrado", () => Messages.ProfileNameBalanced),
        new(BuiltInProfileIds.Moderate, "Moderado", () => Messages.ProfileNameModerate),
        new(BuiltInProfileIds.Custom, "Personalizado", () => Messages.ProfileNameCustom),
    ];

    public static string Display(RoutineProfile profile)
    {
        foreach (var known in Known)
        {
            if (known.Id == profile.Id && string.Equals(profile.Name, known.OriginalName, StringComparison.Ordinal))
                return known.Localized();
        }

        return profile.Name;
    }
}
```

- [ ] **Step 4: Usar el nombre mostrado en la interfaz**

- `ProfileItem.cs:10`: `public string Name { get; } = ProfileNames.Display(profile);` y agregar `using StandFlow.Application.Profiles;`.
- `DashboardViewModel.cs:173`: `RoutineText = Strings.Format(Strings.RoutinePillFormat, ProfileNames.Display(profile));` (agregar `using StandFlow.Application.Profiles;` si no está).
- `RoutinesViewModel.cs:153`: `_activeName = ProfileNames.Display(active);` (mismo `using`).

- [ ] **Step 5: Ejecutar pruebas y compilar**

Run: `dotnet test StandFlow.slnx`
Expected: `Passed!` y compilación sin advertencias (incluye Desktop).

- [ ] **Step 6: Commit**

```bash
git add src/StandFlow.Domain/BuiltInProfileIds.cs src/StandFlow.Infrastructure/Persistence/Seed.cs src/StandFlow.Application/Profiles/ProfileNames.cs src/StandFlow.Desktop/ViewModels/ProfileItem.cs src/StandFlow.Desktop/ViewModels/DashboardViewModel.cs src/StandFlow.Desktop/ViewModels/RoutinesViewModel.cs tests/StandFlow.Tests/Application/ProfileNamesTests.cs
git commit -m "feat: nombres traducidos para los perfiles predefinidos"
```

---

### Task 4: Ajuste `Language` (entidad, migración y servicio)

**Files:**
- Modify: `src/StandFlow.Domain/Entities/UserSettings.cs`
- Modify: `src/StandFlow.Infrastructure/Persistence/StandFlowDbContext.cs:41`
- Create (generado): `src/StandFlow.Infrastructure/Migrations/<timestamp>_AddLanguage.cs` y `.Designer.cs`; modifica `StandFlowDbContextModelSnapshot.cs`
- Modify: `src/StandFlow.Application/Settings/SettingsService.cs` (`SaveAsync`, `Copy`)
- Test: `tests/StandFlow.Tests/Application/SettingsServiceTests.cs`

**Interfaces:**
- Consumes: `LocalizationService.Normalize` (Task 1).
- Produces: `UserSettings.Language` (`string`, `""` por defecto, máximo 10 caracteres).

- [ ] **Step 1: Escribir la prueba que falla**

Agregar en `SettingsServiceTests` (junto a las demás pruebas):

```csharp
    [Fact]
    public async Task Language_is_normalized_and_persisted()
    {
        await using var h = await Harness.CreateAsync();
        var s = await h.Settings.GetAsync();
        Assert.Equal("", s.Language);

        s.Language = "pt-br";
        await h.Settings.SaveAsync(s);
        Assert.Equal("pt-BR", (await h.Db.Settings.GetAsync(Ct)).Language);

        s.Language = "xx";
        await h.Settings.SaveAsync(s);
        Assert.Equal("", (await h.Db.Settings.GetAsync(Ct)).Language);
    }
```

Run: `dotnet test --project tests/StandFlow.Tests --filter-method "StandFlow.Tests.Application.SettingsServiceTests.Language_is_normalized_and_persisted"`
Expected: error de compilación (`UserSettings.Language` no existe).

- [ ] **Step 2: Entidad y configuración de EF**

`UserSettings.cs`, tras `DisplayName`:

```csharp
    /// <summary>Idioma de la interfaz: vacío = idioma de Windows, o un código soportado (en, de, es, fr, pt-BR).</summary>
    public string Language { get; set; } = "";
```

`StandFlowDbContext.cs`, tras la línea de `DisplayName`:

```csharp
            e.Property(x => x.Language).IsRequired().HasMaxLength(10);
```

- [ ] **Step 3: Servicio**

En `SettingsService.cs` agregar `using StandFlow.Application.Localization;`; en `SaveAsync`, tras `saved.DisplayName = s.DisplayName.Trim();`:

```csharp
            saved.Language = LocalizationService.Normalize(s.Language);
```

En `Copy`, tras `DisplayName = s.DisplayName,`:

```csharp
        Language = s.Language,
```

- [ ] **Step 4: Generar la migración**

Run:
```powershell
dotnet tool restore
dotnet ef migrations add AddLanguage -p src/StandFlow.Infrastructure -s src/StandFlow.Infrastructure
```
Expected: `Done.` y archivos `*_AddLanguage.cs`. Verificar que `Up` contiene `AddColumn<string>(name: "Language", table: "Settings", type: "TEXT", maxLength: 10, nullable: false, defaultValue: "")`. Si falla por `Microsoft.Windows.SDK.NET.dll`, seguir el procedimiento de la sección Migraciones del `README.md`.

- [ ] **Step 5: Ejecutar pruebas**

Run: `dotnet test StandFlow.slnx`
Expected: `Passed!` (`TestDb` aplica las migraciones, por lo que valida la nueva).

- [ ] **Step 6: Commit**

```bash
git add src/StandFlow.Domain/Entities/UserSettings.cs src/StandFlow.Infrastructure/Persistence/StandFlowDbContext.cs src/StandFlow.Infrastructure/Migrations src/StandFlow.Application/Settings/SettingsService.cs tests/StandFlow.Tests/Application/SettingsServiceTests.cs
git commit -m "feat: ajuste de idioma en UserSettings con migracion"
```

---

### Task 5: Aplicar el idioma al arrancar y selector en Ajustes

**Files:**
- Modify: `src/StandFlow.Desktop/Resources/Strings.resx` (5 claves nuevas, valores en español)
- Modify: `src/StandFlow.Desktop/Resources/Strings.cs`
- Create: `src/StandFlow.Desktop/Services/LanguageService.cs`
- Modify: `src/StandFlow.Desktop/Hosting/StartupOptions.cs`
- Modify: `src/StandFlow.Desktop/Hosting/AppLifetime.cs`
- Modify: `src/StandFlow.Desktop/Hosting/AppHostBuilder.cs`
- Modify: `src/StandFlow.Desktop/App.xaml.cs`
- Modify: `src/StandFlow.Desktop/ViewModels/SettingsViewModel.cs`
- Modify: `src/StandFlow.Desktop/Views/Pages/SettingsPage.xaml`

**Interfaces:**
- Consumes: `LocalizationService` (Task 1), `UserSettings.Language` (Task 4).
- Produces:
  - `LanguageService`: `OsUiCulture`, `OsFormatCulture`, `ActiveCode`, `Resolve(string?)`, `Apply(string?)`, `ConfigureWpf()`
  - `AppLifetime.RequestRestartAsync()` y `SetRestartHandler(Func<Task>)`
  - `StartupOptions(bool Cleanup, bool Minimized, bool Restarted)`
  - Claves `Strings.SettingsLanguage`, `SettingsLanguageHint`, `LanguageAutomatic`, `LanguageRestartNotice`, `ActionRestartNow`

Esta tarea no tiene pruebas unitarias (el proyecto Desktop no está en el proyecto de pruebas). La verificación es la compilación y la comprobación manual del Step 12.

- [ ] **Step 1: Claves nuevas en `Strings.resx`**

Crear `values-strings.json` (temporal, no se commitea):

```json
{
  "SettingsLanguage": "Idioma",
  "SettingsLanguageHint": "Idioma de la interfaz, las notificaciones y las exportaciones. Se aplica al reiniciar la aplicación.",
  "LanguageAutomatic": "Automático (idioma de Windows)",
  "LanguageRestartNotice": "Reinicia StandFlow para aplicar el nuevo idioma.",
  "ActionRestartNow": "Reiniciar ahora"
}
```

Run: `powershell -File tools/Set-ResxValues.ps1 -Path src/StandFlow.Desktop/Resources/Strings.resx -Json values-strings.json`
Expected: `OK: 5 clave(s) en ...Strings.resx`.

En `Strings.cs`, tras `StatsTopHeader`:

```csharp
    public static string SettingsLanguage => Get(nameof(SettingsLanguage));
    public static string SettingsLanguageHint => Get(nameof(SettingsLanguageHint));
    public static string LanguageAutomatic => Get(nameof(LanguageAutomatic));
    public static string LanguageRestartNotice => Get(nameof(LanguageRestartNotice));
    public static string ActionRestartNow => Get(nameof(ActionRestartNow));
```

- [ ] **Step 2: `LanguageService`**

`src/StandFlow.Desktop/Services/LanguageService.cs`:

```csharp
using System.Globalization;
using System.Windows;
using System.Windows.Markup;

using StandFlow.Application.Localization;

namespace StandFlow.Desktop.Services;

/// <summary>
/// Idioma de la aplicación: recuerda las culturas de Windows al arrancar, fija las del hilo (interfaz y formatos)
/// y el idioma por defecto de WPF. Se crea antes que cualquier texto de interfaz.
/// </summary>
public sealed class LanguageService
{
    private static bool _wpfConfigured;

    /// <summary>Idioma de la interfaz de Windows (capturado al crear el servicio).</summary>
    public CultureInfo OsUiCulture { get; } = CultureInfo.CurrentUICulture;

    /// <summary>Formatos regionales de Windows (capturados al crear el servicio).</summary>
    public CultureInfo OsFormatCulture { get; } = CultureInfo.CurrentCulture;

    /// <summary>Código del idioma aplicado en esta ejecución.</summary>
    public string ActiveCode { get; private set; } = LocalizationService.Fallback;

    /// <summary>Código efectivo para un ajuste guardado ("" = idioma de Windows).</summary>
    public string Resolve(string? setting) => LocalizationService.Resolve(setting, OsUiCulture);

    /// <summary>Fija las culturas de todos los hilos para el ajuste dado.</summary>
    public void Apply(string? setting)
    {
        var code = Resolve(setting);
        var ui = CultureInfo.GetCultureInfo(code);
        var format = LocalizationService.FormatCulture(code, OsFormatCulture);
        CultureInfo.DefaultThreadCurrentUICulture = ui;
        CultureInfo.DefaultThreadCurrentCulture = format;
        CultureInfo.CurrentUICulture = ui;
        CultureInfo.CurrentCulture = format;
        ActiveCode = code;
    }

    /// <summary>
    /// Hace que los enlaces de WPF (StringFormat, fechas) usen la cultura de formatos activa y no en-US.
    /// Una sola vez, antes de crear la primera ventana.
    /// </summary>
    public void ConfigureWpf()
    {
        if (_wpfConfigured) return;
        _wpfConfigured = true;
        FrameworkElement.LanguageProperty.OverrideMetadata(
            typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(CultureInfo.CurrentCulture.IetfLanguageTag)));
    }
}
```

- [ ] **Step 3: `StartupOptions` y `AppLifetime`**

`StartupOptions.cs`:

```csharp
namespace StandFlow.Desktop.Hosting;

/// <summary>
/// Argumentos de línea de comandos: <c>--cleanup</c> (desinstalador), <c>--minimized</c> (inicio con Windows) y
/// <c>--restarted</c> (reinicio pedido desde Configuración: espera a que termine la instancia anterior).
/// </summary>
public sealed record StartupOptions(bool Cleanup, bool Minimized, bool Restarted)
{
    public static StartupOptions Parse(IEnumerable<string> args)
    {
        var set = new HashSet<string>(args, StringComparer.OrdinalIgnoreCase);
        return new StartupOptions(set.Contains("--cleanup"), set.Contains("--minimized"), set.Contains("--restarted"));
    }
}
```

`AppLifetime.cs` (reemplazar el archivo):

```csharp
namespace StandFlow.Desktop.Hosting;

/// <summary>Punto único para pedir "Salir" o "Reiniciar" desde la bandeja o la interfaz.</summary>
public sealed class AppLifetime
{
    private Func<Task>? _exit;
    private Func<Task>? _restart;

    /// <summary>True desde que empezó la salida: la ventana ya no debe cancelar su cierre.</summary>
    public bool IsExiting { get; private set; }

    internal void SetExitHandler(Func<Task> exit) => _exit = exit;

    internal void SetRestartHandler(Func<Task> restart) => _restart = restart;

    internal void MarkExiting() => IsExiting = true;

    public Task RequestExitAsync() => _exit?.Invoke() ?? Task.CompletedTask;

    public Task RequestRestartAsync() => _restart?.Invoke() ?? Task.CompletedTask;
}
```

- [ ] **Step 4: Registrar `LanguageService` en el host**

`AppHostBuilder.cs`: cambiar la firma y registrar el servicio (agregar `using StandFlow.Desktop.Services;` ya existe):

```csharp
    public static IHost Build(AppPaths paths, string exePath, Serilog.ILogger logger, LanguageService language)
```

y, tras `services.AddSerilog(logger, dispose: false);`:

```csharp
        services.AddSingleton(language);
```

- [ ] **Step 5: Arranque en `App.xaml.cs`**

Agregar usings: `using System.Diagnostics;` y `using StandFlow.Application.Localization;`.

Agregar campos tras `private SplashScreen? _splash;`:

```csharp
    private LanguageService? _language;
    private string _exePath = "";

    /// <summary>Espera máxima de una instancia reiniciada a que la anterior suelte la instancia única.</summary>
    private static readonly TimeSpan RestartWait = TimeSpan.FromSeconds(15);
```

En `OnStartup`, reemplazar el bloque desde el comentario `// Interfaz en español (Chile)...` hasta `System.Globalization.CultureInfo.CurrentCulture = culture;` por:

```csharp
        // Primero se capturan las culturas de Windows; hasta leer el ajuste guardado se usa el idioma de Windows
        // (así también salen en el idioma correcto los avisos de error de arranque).
        _language = new LanguageService();
        _language.Apply(LocalizationService.Automatic);
```

Después de `var exePath = ...;` agregar `_exePath = exePath;`.

Reemplazar `_instance = SingleInstanceGuard.TryAcquire(() => Dispatcher.BeginInvoke(OnActivateRequested));` por:

```csharp
        _instance = AcquireInstance(options.Restarted);
```

Agregar el método (junto a `ShowSplash`):

```csharp
    /// <summary>
    /// Toma la instancia única. Tras un reinicio pedido desde Configuración, reintenta hasta que la instancia
    /// anterior termine de salir.
    /// </summary>
    private SingleInstanceGuard? AcquireInstance(bool waitForPrevious)
    {
        var deadline = DateTime.UtcNow + RestartWait;
        while (true)
        {
            var guard = SingleInstanceGuard.TryAcquire(() => Dispatcher.BeginInvoke(OnActivateRequested));
            if (guard is not null || !waitForPrevious || DateTime.UtcNow >= deadline) return guard;
            Thread.Sleep(200);
        }
    }
```

Cambiar `_host = AppHostBuilder.Build(paths, exePath, _rootLogger);` por `_host = AppHostBuilder.Build(paths, exePath, _rootLogger, _language!);`.

Tras `await InitializeDatabaseAsync(services, paths);` (y antes de `var session = _session;`) agregar:

```csharp
            await ApplyStoredLanguageAsync(services);
```

Agregar el método:

```csharp
    /// <summary>Lee el idioma guardado y lo aplica (antes de restaurar la sesión y de crear la interfaz).</summary>
    private async Task ApplyStoredLanguageAsync(IServiceProvider services)
    {
        try
        {
            var stored = await Task.Run(() => services.GetRequiredService<ISettingsRepository>().GetAsync());
            _language!.Apply(stored.Language);
        }
        catch (Exception ex)
        {
            _log?.Warning(ex, "No se pudo leer el idioma guardado: se usa el de Windows.");
        }
    }
```

En `StartShell`, como primeras líneas (antes de `var session = _session!;`):

```csharp
        _language!.ConfigureWpf();
```

y tras `_lifetime.SetExitHandler(() => ExitAsync());`:

```csharp
        _lifetime.SetRestartHandler(RestartAsync);
```

Agregar el método (junto a `ExitAsync`):

```csharp
    /// <summary>"Reiniciar ahora": lanza una instancia nueva (espera la salida de esta) y sale guardando la sesión.</summary>
    private Task RestartAsync()
    {
        try
        {
            Process.Start(new ProcessStartInfo(_exePath, "--restarted") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _log?.Error(ex, "No se pudo lanzar la nueva instancia para reiniciar.");
            return Task.CompletedTask;
        }

        return ExitAsync();
    }
```

(`ISettingsRepository` ya está disponible: `using StandFlow.Application.Abstractions;` existe en el archivo.)

- [ ] **Step 6: `SettingsViewModel`**

Agregar `using StandFlow.Application.Localization;`. En el constructor primario, antes de `ILogger<SettingsViewModel> logger`, añadir:

```csharp
    LanguageService language,
    AppLifetime lifetime,
```

(`AppLifetime` está en `StandFlow.Desktop.Hosting`: agregar `using StandFlow.Desktop.Hosting;`.)

En `Fields` agregar `nameof(SelectedLanguage),`. Tras la lista `Transitions` añadir:

```csharp
    public IReadOnlyList<Option<string>> Languages { get; } =
    [
        new(LocalizationService.Automatic, Strings.LanguageAutomatic),
        new("en", "English"),
        new("de", "Deutsch"),
        new("es", "Español"),
        new("fr", "Français"),
        new("pt-BR", "Português (Brasil)"),
    ];
```

Tras `_selectedTransition`:

```csharp
    [ObservableProperty] private Option<string>? _selectedLanguage;

    /// <summary>El idioma guardado difiere del aplicado en esta ejecución: hay que reiniciar.</summary>
    [ObservableProperty] private bool _restartRequired;
```

En `Apply(UserSettings s)`, tras `SelectedTransition = ...;`:

```csharp
            SelectedLanguage = Languages.First(o => o.Value == LocalizationService.Normalize(s.Language));
            RestartRequired = IsRestartRequired(s.Language);
```

En `SaveAsync`, tras `var displayName = DisplayName;`:

```csharp
        var languageSetting = SelectedLanguage?.Value ?? LocalizationService.Automatic;
```

dentro del `Background.RunAsync`, tras `s.DisplayName = displayName;`:

```csharp
                s.Language = languageSetting;
```

y tras `NoticeMessage = Strings.SettingsSavedMessage;`:

```csharp
            RestartRequired = IsRestartRequired(languageSetting);
```

Agregar, junto a `OpenDataFolder`:

```csharp
    private bool IsRestartRequired(string? setting) => language.Resolve(setting) != language.ActiveCode;

    [RelayCommand]
    private Task RestartAsync() => lifetime.RequestRestartAsync();
```

- [ ] **Step 7: XAML de Ajustes**

En `SettingsPage.xaml`, en `Page.Resources` agregar al inicio:

```xml
        <BooleanToVisibilityConverter x:Key="BoolToVisibility" />
```

En el `StackPanel` de la fila 0, tras el `ui:InfoBar` de éxito, agregar:

```xml
            <Border Margin="0,0,0,8" Padding="12,8" CornerRadius="6"
                    Background="{DynamicResource SfDividerBrush}"
                    Visibility="{Binding RestartRequired, Converter={StaticResource BoolToVisibility}}">
                <Grid>
                    <Grid.ColumnDefinitions>
                        <ColumnDefinition Width="*" />
                        <ColumnDefinition Width="Auto" />
                    </Grid.ColumnDefinitions>
                    <TextBlock VerticalAlignment="Center" TextWrapping="Wrap"
                               Text="{x:Static res:Strings.LanguageRestartNotice}" />
                    <ui:Button Grid.Column="1" Margin="12,0,0,0"
                               Content="{x:Static res:Strings.ActionRestartNow}"
                               Command="{Binding RestartCommand}"
                               AutomationProperties.Name="{x:Static res:Strings.ActionRestartNow}" />
                </Grid>
            </Border>
```

En la tarjeta Apariencia, tras el `ComboBox` del tema (el de `Themes`) y antes de la etiqueta de transición, agregar:

```xml
                                <TextBlock Style="{StaticResource FieldLabel}" Margin="0,16,0,4" Text="{x:Static res:Strings.SettingsLanguage}" />
                                <ComboBox HorizontalAlignment="Stretch"
                                          ItemsSource="{Binding Languages}"
                                          SelectedItem="{Binding SelectedLanguage}"
                                          DisplayMemberPath="Label"
                                          AutomationProperties.Name="{x:Static res:Strings.SettingsLanguage}" />
                                <TextBlock Style="{StaticResource Muted}" Margin="0,6,0,0" TextWrapping="Wrap"
                                           Text="{x:Static res:Strings.SettingsLanguageHint}" />
```

- [ ] **Step 8: Compilar**

Run: `dotnet build StandFlow.slnx`
Expected: `Build succeeded` con 0 advertencias. Si `SfDividerBrush` no es válido en esa posición, usar otro pincel ya existente del archivo `Palette.*.xaml`.

- [ ] **Step 9: Ejecutar pruebas**

Run: `dotnet test StandFlow.slnx`
Expected: `Passed!`.

- [ ] **Step 10: Comprobación manual (idioma guardado y reinicio)**

Run: `dotnet run --project src/StandFlow.Desktop`
1. Abrir Configuración: el selector de idioma muestra "Automático (idioma de Windows)".
2. Elegir "English" y Guardar: aparece la barra "Reinicia StandFlow..." con el botón "Reiniciar ahora" (los textos siguen en español hasta la Task 7).
3. Pulsar "Reiniciar ahora": la aplicación se cierra y vuelve a abrir sola, sin avisar que ya hay una instancia.
4. Volver a Configuración y dejar "Automático".

- [ ] **Step 11: Commit**

```bash
git add src/StandFlow.Desktop/Resources/Strings.resx src/StandFlow.Desktop/Resources/Strings.cs src/StandFlow.Desktop/Services/LanguageService.cs src/StandFlow.Desktop/Hosting/StartupOptions.cs src/StandFlow.Desktop/Hosting/AppLifetime.cs src/StandFlow.Desktop/Hosting/AppHostBuilder.cs src/StandFlow.Desktop/App.xaml.cs src/StandFlow.Desktop/ViewModels/SettingsViewModel.cs src/StandFlow.Desktop/Views/Pages/SettingsPage.xaml
git commit -m "feat(desktop): aplicar el idioma al arrancar y selector de idioma con reinicio"
```

(Borrar `values-strings.json` antes del commit.)

---

### Task 6: Infraestructura de recursos por idioma y prueba de paridad

**Files:**
- Create: `tests/StandFlow.Tests/ResourceParityTests.cs`
- Create: `src/StandFlow.Desktop/Resources/Strings.es.resx` (copia del neutro)
- Create: `src/StandFlow.Application/Resources/Messages.es.resx` (copia del neutro)
- Modify: `src/StandFlow.Desktop/Resources/Strings.cs` (`Get`)
- Modify: `src/StandFlow.Application/Resources/Messages.cs` (`Get`)

**Interfaces:**
- Produces: `ResourceParityTests.Same_keys_and_placeholders_as_neutral(string language)`; los accesores leen con `CultureInfo.CurrentUICulture`.

- [ ] **Step 1: Escribir la prueba de paridad**

`tests/StandFlow.Tests/ResourceParityTests.cs`:

```csharp
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace StandFlow.Tests;

/// <summary>Cada idioma debe tener exactamente las mismas claves y los mismos placeholders {n} que el recurso neutro.</summary>
public class ResourceParityTests
{
    private static readonly (string Dir, string Name)[] ResourceSets =
    [
        ("src/StandFlow.Desktop/Resources", "Strings"),
        ("src/StandFlow.Application/Resources", "Messages"),
    ];

    [Theory]
    [InlineData("es")]
    public void Same_keys_and_placeholders_as_neutral(string language)
    {
        var root = RepoRoot();
        var problems = new List<string>();

        foreach (var (dir, name) in ResourceSets)
        {
            var neutral = Read(Path.Combine(root, dir, $"{name}.resx"));
            var localized = Read(Path.Combine(root, dir, $"{name}.{language}.resx"));

            foreach (var key in neutral.Keys.Except(localized.Keys))
                problems.Add($"{name}.{language}: falta la clave '{key}'.");
            foreach (var key in localized.Keys.Except(neutral.Keys))
                problems.Add($"{name}.{language}: sobra la clave '{key}'.");

            foreach (var (key, value) in neutral)
            {
                if (!localized.TryGetValue(key, out var translated)) continue;
                if (translated.Trim().Length == 0 && value.Trim().Length > 0)
                    problems.Add($"{name}.{language}: '{key}' está vacía.");
                if (!Placeholders(value).SequenceEqual(Placeholders(translated)))
                    problems.Add($"{name}.{language}: '{key}' tiene placeholders distintos ({string.Join(",", Placeholders(value))} frente a {string.Join(",", Placeholders(translated))}).");
            }
        }

        Assert.Empty(problems);
    }

    private static Dictionary<string, string> Read(string path) =>
        XDocument.Load(path).Root!.Elements("data").ToDictionary(
            e => (string)e.Attribute("name")!,
            e => (string?)e.Element("value") ?? "");

    private static int[] Placeholders(string value) =>
        Regex.Matches(value, @"\{(\d+)(?::[^}]*)?\}")
            .Select(m => int.Parse(m.Groups[1].Value))
            .Distinct()
            .Order()
            .ToArray();

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "StandFlow.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("No se encontró StandFlow.slnx.");
    }
}
```

Run: `dotnet test --project tests/StandFlow.Tests --filter-class "StandFlow.Tests.ResourceParityTests"`
Expected: FAIL (`FileNotFoundException` de `Strings.es.resx`).

- [ ] **Step 2: Crear los satélites en español**

Run:
```powershell
Copy-Item src/StandFlow.Desktop/Resources/Strings.resx src/StandFlow.Desktop/Resources/Strings.es.resx
Copy-Item src/StandFlow.Application/Resources/Messages.resx src/StandFlow.Application/Resources/Messages.es.resx
```
(En este punto el neutro todavía está en español, así que `es` queda idéntico. La Task 7 lo pasa a inglés.)

- [ ] **Step 3: Los accesores leen la cultura de interfaz**

En `Strings.cs` y `Messages.cs`, cambiar `CultureInfo.InvariantCulture` por `CultureInfo.CurrentUICulture` en `Get`:

```csharp
    private static string Get(string name) =>
        Manager.GetString(name, CultureInfo.CurrentUICulture)
        ?? throw new InvalidOperationException($"Falta el texto '{name}' en Strings.resx.");
```

(`Messages.cs`: mismo cambio, con `Messages.resx` en el mensaje.) Actualizar también el resumen XML de ambas clases: "recurso neutro, en inglés; el español y los demás idiomas están en archivos satélite `*.xx.resx`".

- [ ] **Step 4: Ejecutar pruebas**

Run: `dotnet test StandFlow.slnx`
Expected: `Passed!` (la cultura de las pruebas es `es`, que lee `Strings.es.resx`/`Messages.es.resx`).

- [ ] **Step 5: Commit**

```bash
git add tests/StandFlow.Tests/ResourceParityTests.cs src/StandFlow.Desktop/Resources/Strings.es.resx src/StandFlow.Application/Resources/Messages.es.resx src/StandFlow.Desktop/Resources/Strings.cs src/StandFlow.Application/Resources/Messages.cs
git commit -m "feat: recursos por idioma (es) y prueba de paridad de claves"
```

---

### Task 7: Inglés como recurso neutro

**Files:**
- Modify: `src/StandFlow.Desktop/Resources/Strings.resx` (todos los valores a inglés)
- Modify: `src/StandFlow.Application/Resources/Messages.resx` (todos los valores a inglés)
- Modify: `Directory.Build.props` (`NeutralLanguage`)
- Test: `tests/StandFlow.Tests/Application/EnglishTextsTests.cs`

**Reglas de traducción (aplican a esta y a las Tasks 8-10):**
- Cada valor se traduce del español de `*.es.resx` (fuente de verdad).
- Conservar todos los placeholders (`{0}`, `{1}:0`...), saltos de línea (`\n` en el JSON), espacios iniciales y finales, símbolos (`·`, `%`) y la marca `StandFlow`.
- Tono: directo y amable, segunda persona informal donde el idioma lo permita (en inglés "you"; en alemán "du"; en francés "tu"; en portugués "você").
- Textos de botones y menús: breves, sin punto final si el español no lo tiene.
- Terminología (usar siempre la misma):

| Español | English | Deutsch | Français | Português (Brasil) |
|---|---|---|---|---|
| Sentado | Sitting | Sitzen | Assis | Sentado |
| De pie | Standing | Stehen | Debout | Em pé |
| Movimiento | Movement | Bewegung | Mouvement | Movimento |
| Rutina | Routine | Routine | Routine | Rotina |
| Perfil | Profile | Profil | Profil | Perfil |
| Jornada | Workday | Arbeitstag | Journée de travail | Jornada de trabalho |
| Inicio (navegación) | Home | Start | Accueil | Início |
| Estadísticas | Statistics | Statistiken | Statistiques | Estatísticas |
| Historial | History | Verlauf | Historique | Histórico |
| Configuración | Settings | Einstellungen | Paramètres | Configurações |
| Pausar / Reanudar | Pause / Resume | Pausieren / Fortsetzen | Mettre en pause / Reprendre | Pausar / Retomar |
| Posponer | Snooze | Später erinnern | Reporter | Adiar |
| Objetivo | Goal | Ziel | Objectif | Meta |
| Integrado (insignia) | Built-in | Integriert | Intégré | Integrado |
| Cumplimiento | Compliance | Einhaltung | Respect du plan | Cumprimento |
| Bandeja del sistema | system tray | Infobereich | zone de notification | bandeja do sistema |
| Ya cambié | Done switching | Gewechselt | C'est fait | Já troquei |

- Los nombres de día cortos (`DayMondayShort`...) usan 2-3 letras según la convención del idioma (en: Mon, Tue, ...; de: Mo, Di, ...; fr: Lun, Mar, ...; pt-BR: Seg, Ter, ...).
- Cada archivo traducido se genera copiando el neutro y aplicando un JSON con **todas** las claves del archivo (`tools/Set-ResxValues.ps1`). La prueba de paridad confirma que no falta ninguna.

**Interfaces:**
- Consumes: todas las claves de `Strings` y `Messages` (Tasks 2 y 5), `TestCulture.Use` (Task 1).
- Produces: textos neutros en inglés. Valores que fijan las pruebas de esta tarea: `Messages.TransitionToStandingTitle` = `Time to stand up`; `ActivitySitting` = `Sitting`; `ProfileNameBeginner` = `Beginner`; `ProfileCopySuffix` = ` (copy)`; `ProfileCopySuffixNumberedFormat` = ` (copy {0})`; `CsvColumns` = `Id|Date|Activity|Start|End|PlannedMin|ActualMin|PausedMin|Status|Reason|Edited`; `CsvStatusCompleted` = `Completed`; `CsvReasonPlannedTransition` = `Planned transition`; `CsvNo` = `No`; `ProfileNameModerate` = `Moderate`.

- [ ] **Step 1: Escribir las pruebas (fallan: el neutro sigue en español)**

`tests/StandFlow.Tests/Application/EnglishTextsTests.cs`:

```csharp
using System.Text;
using StandFlow.Application.Export;
using StandFlow.Application.Profiles;
using StandFlow.Application.Sessions;
using StandFlow.Domain;
using StandFlow.Domain.Entities;
using StandFlow.Domain.Statistics;
using StandFlow.Domain.Timer;
using StandFlow.Infrastructure.Persistence;
using StandFlow.Tests.Fakes;

namespace StandFlow.Tests.Application;

public class EnglishTextsTests
{
    private static TimeSpan M(double m) => TimeSpan.FromMinutes(m);

    [Fact]
    public void Notification_titles_use_english_when_the_ui_culture_is_not_translated()
    {
        using var _ = TestCulture.Use("ja", "ja-JP");
        var d = new RoutineDurations(M(60), M(30), M(5), true);

        Assert.Equal("Time to stand up", NotificationComposer.TransitionTitle(ActivityType.Standing, d));
        Assert.Equal("Sitting", NotificationComposer.ActivityName(ActivityType.Sitting));
    }

    [Fact]
    public void Seeded_profile_names_are_translated_by_id_only_while_unchanged()
    {
        using var _ = TestCulture.Use("en", "en-US");

        Assert.Equal("Beginner", ProfileNames.Display(new RoutineProfile { Id = BuiltInProfileIds.Beginner, Name = "Principiante" }));
        Assert.Equal("Mi rutina", ProfileNames.Display(new RoutineProfile { Id = BuiltInProfileIds.Custom, Name = "Mi rutina" }));
        Assert.Equal("Moderado", ProfileNames.Display(new RoutineProfile { Id = Guid.NewGuid(), Name = "Moderado" }));
    }

    [Fact]
    public async Task Duplicating_a_builtin_profile_names_the_copy_in_english()
    {
        await using var db = await ProfileHarness.CreateAsync();
        using var _ = TestCulture.Use("en", "en-US");

        var first = await db.Profiles.DuplicateAsync(Seed.ModerateId);
        var second = await db.Profiles.DuplicateAsync(Seed.ModerateId);

        Assert.Equal("Moderate (copy)", first.Name);
        Assert.Equal("Moderate (copy 2)", second.Name);
    }

    [Fact]
    public async Task Csv_is_written_in_english()
    {
        using var _ = TestCulture.Use("en", "en-US");
        var start = new DateTimeOffset(2026, 11, 30, 13, 0, 0, TimeSpan.Zero);
        var seg = new SegmentRecord(Guid.Parse("11111111-1111-1111-1111-111111111111"), ActivityType.Sitting, start,
            start.AddMinutes(60), 3600, 2730, 870, SegmentStatus.Completed, EndReason.PlannedTransition, false, []);
        using var ms = new MemoryStream();

        await CsvExporter.WriteAsync(ms, [seg], TestZones.Minus3);

        var lines = new UTF8Encoding(false).GetString(ms.ToArray(), 3, ms.ToArray().Length - 3).Split("\r\n");
        Assert.Equal("Id,Date,Activity,Start,End,PlannedMin,ActualMin,PausedMin,Status,Reason,Edited", lines[0]);
        Assert.Equal(
            "11111111-1111-1111-1111-111111111111,2026-11-30,Sitting,2026-11-30T10:00:00,2026-11-30T11:00:00,60.0,45.5,14.5,Completed,Planned transition,No",
            lines[1]);
    }
}
```

La prueba de duplicado necesita un arnés mínimo de `ProfileService`. Agregar al final del mismo archivo:

```csharp
internal sealed class ProfileHarness : IAsyncDisposable
{
    private readonly TestDb _db;
    private readonly SessionService _session;

    public ProfileService Profiles { get; }

    private ProfileHarness(TestDb db)
    {
        _db = db;
        var clock = new FakeClock(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero), TestZones.Minus3);
        _session = new SessionService(clock, db.Settings, db.Profiles, db.Activity, db.Snapshots,
            new FakeScheduler(clock), new FakeNotificationService(), new FakeSoundPlayer(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<SessionService>.Instance);
        Profiles = new ProfileService(db.Profiles, db.Settings, _session, new StandFlow.Application.Settings.SettingsGate());
    }

    public static async Task<ProfileHarness> CreateAsync() => new(await TestDb.CreateAsync());

    public async ValueTask DisposeAsync()
    {
        await _session.DisposeAsync();
        _db.Dispose();
    }
}
```

Run: `dotnet test --project tests/StandFlow.Tests --filter-class "StandFlow.Tests.Application.EnglishTextsTests"`
Expected: FAIL (los textos neutros siguen en español).

- [ ] **Step 2: Escribir el JSON en inglés de `Messages.resx`**

Crear `values-messages-en.json` (temporal) con **todas** las claves de `Messages.resx` (las originales y las de la Task 2) traducidas del español de `Messages.es.resx`, siguiendo las reglas y los valores fijados en Interfaces. Claves obligatorias (comprobar con `Select-String '<data name' Messages.es.resx`): `TransitionToStandingTitle`, `TransitionToStandingBody`, `TransitionToSittingTitle`, `TransitionToSittingBody`, `TransitionToMovementTitle`, `TransitionToMovementBody`, `TransitionReminderBody`, `EarlyReminderTitle`, `GoalTitle`, `GoalBody`, `StartPromptTitle`, `StartPromptBody`, `EndPromptTitle`, `EndPromptBody`, `ButtonConfirm`, `ButtonSnooze`, `ButtonExtend5`, `ButtonStartDay`, `ButtonEndDay`, `ButtonKeepWorking`, `ActivitySitting`, `ActivityStanding`, `ActivityMovement` y las 41 de `values-messages.json`.

Ejemplo del comienzo del archivo:

```json
{
  "TransitionToStandingTitle": "Time to stand up",
  "TransitionToStandingBody": "You have been sitting for {0} min.",
  "TransitionToSittingTitle": "Time to sit down",
  "TransitionToSittingBody": "{0} completed.",
  "TransitionToMovementTitle": "Walk or stretch for {0} minutes",
  "TransitionToMovementBody": "A good time to move around.",
  "TransitionReminderBody": "Reminder",
  "EarlyReminderTitle": "In {0} min it's time for: {1}",
  "ActivitySitting": "Sitting",
  "ActivityStanding": "Standing",
  "ActivityMovement": "Movement",
  "ProfileCopySuffix": " (copy)",
  "ProfileCopySuffixNumberedFormat": " (copy {0})",
  "CsvColumns": "Id|Date|Activity|Start|End|PlannedMin|ActualMin|PausedMin|Status|Reason|Edited"
}
```

(El archivo real contiene todas las claves, no solo estas.)

Run: `powershell -File tools/Set-ResxValues.ps1 -Path src/StandFlow.Application/Resources/Messages.resx -Json values-messages-en.json`
Expected: `OK: 64 clave(s) en ...Messages.resx`.

- [ ] **Step 3: Escribir el JSON en inglés de `Strings.resx`**

Crear `values-strings-en.json` (temporal) con **todas** las claves de `Strings.resx` (≈289) traducidas del español de `Strings.es.resx`. Las claves se obtienen con:

```powershell
([xml](Get-Content -Raw -Encoding UTF8 src/StandFlow.Desktop/Resources/Strings.es.resx)).root.data | ForEach-Object { $_.name }
```

Run: `powershell -File tools/Set-ResxValues.ps1 -Path src/StandFlow.Desktop/Resources/Strings.resx -Json values-strings-en.json`
Expected: `OK: <N> clave(s)` con N igual al número de claves de `Strings.es.resx`.

- [ ] **Step 4: Idioma neutro de los ensamblados**

`Directory.Build.props`, dentro del `PropertyGroup`:

```xml
    <NeutralLanguage>en</NeutralLanguage>
```

- [ ] **Step 5: Ejecutar todas las pruebas**

Run: `dotnet test StandFlow.slnx`
Expected: `Passed!`. Las pruebas existentes siguen en español porque la cultura de pruebas es `es` (lee los satélites `.es`); `EnglishTextsTests` pasa; `ResourceParityTests("es")` pasa (paridad `es` frente al neutro inglés).

- [ ] **Step 6: Commit**

```bash
git add Directory.Build.props src/StandFlow.Desktop/Resources/Strings.resx src/StandFlow.Application/Resources/Messages.resx tests/StandFlow.Tests/Application/EnglishTextsTests.cs
git commit -m "feat: ingles como idioma neutro (fallback) de la aplicacion"
```

---

### Task 8: Alemán

**Files:**
- Create: `src/StandFlow.Desktop/Resources/Strings.de.resx`
- Create: `src/StandFlow.Application/Resources/Messages.de.resx`
- Modify: `tests/StandFlow.Tests/ResourceParityTests.cs` (agregar `[InlineData("de")]`)

**Interfaces:**
- Consumes: reglas y glosario de la Task 7; claves de `Strings.es.resx` y `Messages.es.resx`.

- [ ] **Step 1: Agregar el idioma a la prueba de paridad (falla)**

En `ResourceParityTests`, bajo `[InlineData("es")]` agregar `[InlineData("de")]`.

Run: `dotnet test --project tests/StandFlow.Tests --filter-class "StandFlow.Tests.ResourceParityTests"`
Expected: FAIL para `de` (`FileNotFoundException`).

- [ ] **Step 2: Crear los archivos copiando el neutro**

```powershell
Copy-Item src/StandFlow.Desktop/Resources/Strings.resx src/StandFlow.Desktop/Resources/Strings.de.resx
Copy-Item src/StandFlow.Application/Resources/Messages.resx src/StandFlow.Application/Resources/Messages.de.resx
```

- [ ] **Step 3: Escribir los JSON en alemán**

Crear `values-messages-de.json` y `values-strings-de.json` (temporales) con **todas** las claves, traducidas del español, con las reglas y el glosario de la Task 7 (tuteo "du"; sustantivos en mayúscula según la ortografía alemana; formato `{0}` intacto). Ejemplos de referencia:

```json
{
  "TransitionToStandingTitle": "Zeit, im Stehen zu arbeiten",
  "TransitionToStandingBody": "Du sitzt seit {0} Min.",
  "ActivitySitting": "Sitzen",
  "ActivityStanding": "Stehen",
  "ActivityMovement": "Bewegung",
  "ButtonSnooze": "{0} Min. später erinnern"
}
```

- [ ] **Step 4: Aplicar los JSON**

```powershell
powershell -File tools/Set-ResxValues.ps1 -Path src/StandFlow.Application/Resources/Messages.de.resx -Json values-messages-de.json
powershell -File tools/Set-ResxValues.ps1 -Path src/StandFlow.Desktop/Resources/Strings.de.resx -Json values-strings-de.json
```
Expected: `OK:` con el mismo número de claves que el neutro en cada archivo.

- [ ] **Step 5: Ejecutar la prueba de paridad**

Run: `dotnet test --project tests/StandFlow.Tests --filter-class "StandFlow.Tests.ResourceParityTests"`
Expected: `Passed!` para `es` y `de`. Corregir cualquier clave o placeholder señalado.

- [ ] **Step 6: Commit**

```bash
git add src/StandFlow.Desktop/Resources/Strings.de.resx src/StandFlow.Application/Resources/Messages.de.resx tests/StandFlow.Tests/ResourceParityTests.cs
git commit -m "feat: traduccion al aleman"
```

---

### Task 9: Francés

**Files:**
- Create: `src/StandFlow.Desktop/Resources/Strings.fr.resx`
- Create: `src/StandFlow.Application/Resources/Messages.fr.resx`
- Modify: `tests/StandFlow.Tests/ResourceParityTests.cs` (agregar `[InlineData("fr")]`)

**Interfaces:**
- Consumes: reglas y glosario de la Task 7.

- [ ] **Step 1: Agregar `[InlineData("fr")]` a la prueba de paridad y ver el fallo**

Run: `dotnet test --project tests/StandFlow.Tests --filter-class "StandFlow.Tests.ResourceParityTests"`
Expected: FAIL para `fr`.

- [ ] **Step 2: Crear los archivos copiando el neutro**

```powershell
Copy-Item src/StandFlow.Desktop/Resources/Strings.resx src/StandFlow.Desktop/Resources/Strings.fr.resx
Copy-Item src/StandFlow.Application/Resources/Messages.resx src/StandFlow.Application/Resources/Messages.fr.resx
```

- [ ] **Step 3: Escribir los JSON en francés**

Crear `values-messages-fr.json` y `values-strings-fr.json` (temporales) con **todas** las claves, traducidas del español con las reglas y el glosario de la Task 7 (tuteo "tu"; espacio fino antes de `:`, `?`, `!` según la tipografía francesa; apóstrofo recto `'`). Ejemplos:

```json
{
  "TransitionToStandingTitle": "C'est l'heure de travailler debout",
  "TransitionToStandingBody": "Tu es assis depuis {0} min.",
  "ActivitySitting": "Assis",
  "ActivityStanding": "Debout",
  "ActivityMovement": "Mouvement",
  "ButtonSnooze": "Reporter de {0} min"
}
```

- [ ] **Step 4: Aplicar los JSON**

```powershell
powershell -File tools/Set-ResxValues.ps1 -Path src/StandFlow.Application/Resources/Messages.fr.resx -Json values-messages-fr.json
powershell -File tools/Set-ResxValues.ps1 -Path src/StandFlow.Desktop/Resources/Strings.fr.resx -Json values-strings-fr.json
```
Expected: `OK:` con el mismo número de claves que el neutro.

- [ ] **Step 5: Ejecutar la prueba de paridad**

Run: `dotnet test --project tests/StandFlow.Tests --filter-class "StandFlow.Tests.ResourceParityTests"`
Expected: `Passed!` para `es`, `de` y `fr`.

- [ ] **Step 6: Commit**

```bash
git add src/StandFlow.Desktop/Resources/Strings.fr.resx src/StandFlow.Application/Resources/Messages.fr.resx tests/StandFlow.Tests/ResourceParityTests.cs
git commit -m "feat: traduccion al frances"
```

---

### Task 10: Portugués de Brasil

**Files:**
- Create: `src/StandFlow.Desktop/Resources/Strings.pt-BR.resx`
- Create: `src/StandFlow.Application/Resources/Messages.pt-BR.resx`
- Modify: `tests/StandFlow.Tests/ResourceParityTests.cs` (agregar `[InlineData("pt-BR")]`)

**Interfaces:**
- Consumes: reglas y glosario de la Task 7.

- [ ] **Step 1: Agregar `[InlineData("pt-BR")]` a la prueba de paridad y ver el fallo**

Run: `dotnet test --project tests/StandFlow.Tests --filter-class "StandFlow.Tests.ResourceParityTests"`
Expected: FAIL para `pt-BR`.

- [ ] **Step 2: Crear los archivos copiando el neutro**

```powershell
Copy-Item src/StandFlow.Desktop/Resources/Strings.resx src/StandFlow.Desktop/Resources/Strings.pt-BR.resx
Copy-Item src/StandFlow.Application/Resources/Messages.resx src/StandFlow.Application/Resources/Messages.pt-BR.resx
```

- [ ] **Step 3: Escribir los JSON en portugués de Brasil**

Crear `values-messages-pt-BR.json` y `values-strings-pt-BR.json` (temporales) con **todas** las claves, traducidas del español con las reglas y el glosario de la Task 7 (tratamiento "você"; ortografía de Brasil). Ejemplos:

```json
{
  "TransitionToStandingTitle": "Hora de trabalhar em pé",
  "TransitionToStandingBody": "Você está sentado há {0} min.",
  "ActivitySitting": "Sentado",
  "ActivityStanding": "Em pé",
  "ActivityMovement": "Movimento",
  "ButtonSnooze": "Adiar {0} min"
}
```

- [ ] **Step 4: Aplicar los JSON**

```powershell
powershell -File tools/Set-ResxValues.ps1 -Path src/StandFlow.Application/Resources/Messages.pt-BR.resx -Json values-messages-pt-BR.json
powershell -File tools/Set-ResxValues.ps1 -Path src/StandFlow.Desktop/Resources/Strings.pt-BR.resx -Json values-strings-pt-BR.json
```
Expected: `OK:` con el mismo número de claves que el neutro.

- [ ] **Step 5: Ejecutar la prueba de paridad**

Run: `dotnet test --project tests/StandFlow.Tests --filter-class "StandFlow.Tests.ResourceParityTests"`
Expected: `Passed!` para los 4 idiomas.

- [ ] **Step 6: Commit**

```bash
git add src/StandFlow.Desktop/Resources/Strings.pt-BR.resx src/StandFlow.Application/Resources/Messages.pt-BR.resx tests/StandFlow.Tests/ResourceParityTests.cs
git commit -m "feat: traduccion al portugues de Brasil"
```

---

### Task 11: Verificación final, publicación y documentación

**Files:**
- Create: `tests/StandFlow.Tests/Application/LocalizedMessagesTests.cs`
- Modify: `README.md` (sección Idiomas)

**Interfaces:**
- Consumes: todo lo anterior.

- [ ] **Step 1: Prueba de que cada idioma traduce las validaciones y las notificaciones**

`tests/StandFlow.Tests/Application/LocalizedMessagesTests.cs`:

```csharp
using System.Globalization;
using StandFlow.Application.Localization;
using StandFlow.Application.Sessions;
using StandFlow.Domain;
using StandFlow.Domain.Timer;

namespace StandFlow.Tests.Application;

public class LocalizedMessagesTests
{
    private static TimeSpan M(double m) => TimeSpan.FromMinutes(m);

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("fr")]
    [InlineData("pt-BR")]
    public void Notification_titles_differ_from_spanish_in_every_translated_language(string code)
    {
        var d = new RoutineDurations(M(60), M(30), M(5), true);
        var spanish = NotificationComposer.TransitionTitle(ActivityType.Standing, d);

        using var _ = TestCulture.Use(code, LocalizationService.FormatCulture(code, CultureInfo.InvariantCulture).Name);

        var translated = NotificationComposer.TransitionTitle(ActivityType.Standing, d);
        Assert.NotEqual(spanish, translated);
        Assert.False(string.IsNullOrWhiteSpace(translated));
    }
}
```

Run: `dotnet test StandFlow.slnx`
Expected: `Passed!`.

- [ ] **Step 2: Comprobar que los satélites salen en la compilación**

Run:
```powershell
dotnet build src/StandFlow.Desktop -c Release
Get-ChildItem src/StandFlow.Desktop/bin/Release -Recurse -Filter "StandFlow.resources.dll" | ForEach-Object { $_.Directory.Name }
```
Expected: aparecen las carpetas `es`, `de`, `fr` y `pt-BR` (cada una con `StandFlow.resources.dll`). Si no aparece alguna, revisar el nombre del archivo `.resx` (debe ser `Strings.<cultura>.resx`).

- [ ] **Step 3: Comprobar que la publicación incluye los satélites**

Run:
```powershell
dotnet publish src/StandFlow.Desktop -c Release -r win-x64 --self-contained -o artifacts/verify-i18n
Get-ChildItem artifacts/verify-i18n -Directory | Where-Object { $_.Name -in 'es','de','fr','pt-BR' } | ForEach-Object Name
Remove-Item artifacts/verify-i18n -Recurse -Force
```
Expected: se listan `de`, `es`, `fr`, `pt-BR`. (`artifacts/` no se versiona.)

- [ ] **Step 4: Comprobación manual por idioma**

Run: `dotnet run --project src/StandFlow.Desktop`. Para cada idioma (English, Deutsch, Español, Français, Português (Brasil)): elegirlo en Configuración, Guardar, "Reiniciar ahora", y revisar:
1. Todas las páginas (Inicio, Rutinas, Estadísticas, Historial, Configuración): sin textos en español residuales (salvo en español) ni claves vacías.
2. Textos de alemán y francés: sin recortes en botones, etiquetas y tarjetas; ajustar el texto del recurso si algún botón se desborda.
3. Menú de la bandeja y su tooltip.
4. Rutinas: los 4 perfiles predefinidos muestran su nombre traducido; "Duplicar" crea "X (copy)" en inglés.
5. Historial: exportar CSV y abrirlo: encabezados en el idioma elegido.
6. Una notificación (iniciar jornada y esperar el primer cambio, o usar "Siguiente actividad") en el idioma elegido.
7. Con "Automático" y Windows en un idioma no soportado: inglés.

Dejar el selector en "Automático" al terminar.

- [ ] **Step 5: Documentar**

En `README.md`, antes de `## Migraciones`, agregar:

```markdown
## Idiomas

La aplicación usa el idioma de Windows (inglés, alemán, español, francés o portugués de Brasil); si no está soportado usa inglés. Se puede fijar en Configuración > Apariencia > Idioma (se aplica al reiniciar).

Los textos están en `src/StandFlow.Desktop/Resources/Strings*.resx` (interfaz) y `src/StandFlow.Application/Resources/Messages*.resx` (notificaciones, validaciones y CSV). El archivo sin sufijo es el inglés (idioma neutro); cada idioma tiene su `*.<código>.resx`.

Para agregar un idioma:

1. Copiar `Strings.resx` y `Messages.resx` como `Strings.<código>.resx` y `Messages.<código>.resx`, y traducir los valores con `tools/Set-ResxValues.ps1`.
2. Añadir el código a `LocalizationService` (`SupportedCodes`, `Resolve` y `FormatCulture`) y a `SettingsViewModel.Languages`.
3. Añadir el código a `ResourceParityTests` y a `LocalizedMessagesTests`.

`ResourceParityTests` falla si a un idioma le falta una clave o cambia los placeholders `{n}`.
```

- [ ] **Step 6: Limpiar y commitear**

```powershell
Remove-Item values-*.json -ErrorAction SilentlyContinue
git status --short
```
Expected: no queda ningún `values-*.json`.

```bash
git add tests/StandFlow.Tests/Application/LocalizedMessagesTests.cs README.md
git commit -m "docs: seccion de idiomas y prueba de notificaciones traducidas"
```

---

## Self-Review

**Cobertura de la especificación**
- Recursos y fallback a inglés (spec §1): Tasks 6 y 7 (neutro inglés, `*.es`), Tasks 8-10 (`de`, `fr`, `pt-BR`); `Strings.Get` y `Messages.Get` con `CurrentUICulture`: Task 6.
- `LocalizationService` y aplicación de culturas (spec §2): Task 1 (puro) y Task 5 (`LanguageService`, lectura del ajuste antes de la sesión y de la ventana, fallback a idioma de Windows si falla la lectura).
- Ajuste `Language` con migración y normalización (spec §3): Task 4.
- Selector en Ajustes con aviso y botón de reinicio (spec §3): Task 5 (`SettingsViewModel`, `SettingsPage.xaml`, `--restarted`).
- Perfiles predefinidos (spec §4): Task 3 (traducción por id solo mientras conserven el nombre sembrado).
- CSV por idioma con separador y números válidos por cultura (spec §4): Task 2. Se amplió a `ListSeparator` de la cultura de formatos en lugar de un `;` fijo, porque `;` no abre bien en Excel en inglés.
- Textos escritos a mano (spec §4): Task 2 externaliza validaciones, perfiles y CSV. La revisión de los XAML y de la bandeja no encontró textos fijos.
- Registros en español: sin cambios.
- Pruebas (spec §5): `LocalizationServiceTests` (Task 1), `ResourceParityTests` (Tasks 6, 8-10), `SettingsServiceTests` para `Language` (Task 4), `ProfileNamesTests` y `EnglishTextsTests` (Tasks 3 y 7), `LocalizedMessagesTests` (Task 11).
- Riesgos de la especificación: traducciones y desbordes de texto en alemán y francés se revisan en la Task 11, Step 4.

**Diferencias con la especificación (decisiones tomadas durante el plan)**
- La cultura de formatos conserva la región de Windows cuando su idioma coincide con el de la aplicación (ejemplo: `es-CL`), en lugar de forzar `es-ES`. Así no se pierde el comportamiento actual de fechas y números para un usuario chileno.
- Las fechas del historial, las estadísticas y el dashboard siguen en `dd/MM/yyyy` y `HH:mm` fijos (invariantes), como hoy. Los `DatePicker` y los números siguen la cultura de formatos.
- El instalador (`installer/StandFlow.iss`) sigue solo en español: fuera del alcance.

**Escaneo de placeholders:** los pasos de traducción (Tasks 7-10) describen el procedimiento con reglas, glosario, ejemplos y una verificación automática (paridad), pero no listan las ≈310 traducciones por idioma en este documento; se generan en la ejecución a partir de los `.resx` en español.

**Consistencia de tipos:** `LocalizationService.Normalize/Resolve/FormatCulture` (Task 1) coinciden con su uso en Tasks 4 y 5; `Messages.Format` y las claves `Profile*`/`Csv*`/`Settings*` (Task 2) coinciden con `ProfileNames` (Task 3), `ProfileService` y `CsvExporter`; `BuiltInProfileIds` (Task 3) coincide con `EnglishTextsTests`; `AppLifetime.RequestRestartAsync` y `SetRestartHandler` (Task 5) coinciden con `SettingsViewModel` y `App`; `TestCulture.Use(ui, format)` (Task 1) coincide con todas las pruebas que lo usan.
