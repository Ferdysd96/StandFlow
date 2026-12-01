# StandFlow

**A free, offline sit-stand timer for Windows.** StandFlow guides you between sitting, standing and moving through your workday, records the time you actually spend in each position, and shows your progress in statistics you can export to CSV.

No account. No telemetry. No servers: your data stays on your computer.

[English](README.md) · [Español](README.es.md) · [Install guide (Spanish)](docs/INSTALL.md)

## Features

- **Routine profiles.** Built-in presets (sitting / standing / moving in minutes: 45/10/5, 35/20/5 and 60/30/5) plus custom profiles.
- **Notifications** with sound, early reminders and snooze. Only during your work days and hours, unless you allow otherwise.
- **System tray** with a live countdown and quick controls (pause, skip, next position).
- **Idle, lock and sleep detection.** The timer pauses when you step away and never counts sleep as activity.
- **Statistics** by day, week or month: time per position, daily standing goal, goal completion and session compliance.
- **Editable history** and **CSV export** (UTF-8 with BOM, `;` separator, opens in Excel).
- **Start with Windows**, minimized to the tray. Portable mode: keep all data next to the executable.
- **Five languages:** English, German, Spanish, French and Brazilian Portuguese. Follows the Windows language by default.
- **Privacy first:** fully offline, no telemetry, no network calls.

## Download

Install StandFlow from the **[Microsoft Store](https://apps.microsoft.com/detail/9NQ5M09NRLB1)** with one click. Updates arrive through the Store.

You can also build it from source ([Development](#development)) or create the portable ZIP and installer with `build.ps1` ([Publishing](#publishing)).

## Requirements

- Windows 10 (build 19041) or later, 64-bit. The published app includes .NET; you don't need to install it.
- To build from source: .NET SDK 10.0.400 or later (see `global.json`).
- Optional, for the installer: [Inno Setup 6](https://jrsoftware.org/isinfo.php) (`winget install JRSoftware.InnoSetup`).

## Installation

Build the portable ZIP or the installer with `build.ps1` (see [Publishing](#publishing)). The installer is per-user and does not require administrator rights.

The installer is not code-signed, so Windows SmartScreen may show "Windows protected your PC". Click **More info**, then **Run anyway**. The Spanish install guide ([docs/INSTALL.md](docs/INSTALL.md)) covers the steps in more detail.

## Development

```powershell
dotnet build StandFlow.slnx
dotnet test StandFlow.slnx
dotnet run --project src/StandFlow.Desktop
```

The build treats warnings as errors (`TreatWarningsAsErrors`).

Application arguments: `--minimized` (starts in the tray) and `--cleanup` (removes the records the app creates, such as auto-start and notification registration; the uninstaller uses it).

## Project structure

```
src/StandFlow.Domain          Pure rules: timer, policies, statistics
src/StandFlow.Application     Use cases and abstractions (sessions, profiles, history, export)
src/StandFlow.Infrastructure  EF Core + SQLite, migrations, notifications, data paths
src/StandFlow.Desktop         WPF UI (WPF-UI), tray, host startup (StandFlow.exe)
tests/StandFlow.Tests         xUnit v3 tests
tools/make-icon.ps1           Generates the multi-size icon
installer/StandFlow.iss       Inno Setup script
build.ps1                     Tests + publish + portable ZIP + installer
```

## Localization

The app follows the Windows language (English, German, Spanish, French or Brazilian Portuguese) and falls back to English. You can change it in **Settings > Appearance > Language**; the change applies after a restart.

Texts live in `src/StandFlow.Desktop/Resources/Strings*.resx` (UI) and `src/StandFlow.Application/Resources/Messages*.resx` (notifications, validation and CSV). The file without a suffix is the neutral (English) resource; each language has its own `*.<code>.resx`.

To add a language:

1. Copy `Strings.resx` and `Messages.resx` as `Strings.<code>.resx` and `Messages.<code>.resx`, then translate the values with `tools/Set-ResxValues.ps1`.
2. Add the code to `LocalizationService` (`SupportedCodes`, `Resolve` and `FormatCulture`) and to `SettingsViewModel.Languages`.
3. Add the code to `ResourceParityTests` and `LocalizedMessagesTests`.

`ResourceParityTests` fails if a language is missing a key or changes the `{n}` placeholders.

## Migrations

The `dotnet-ef` tool is pinned in `.config/dotnet-tools.json`:

```powershell
dotnet tool restore
dotnet ef migrations add <Name> -p src/StandFlow.Infrastructure -s src/StandFlow.Infrastructure
```

The project uses an `IDesignTimeDbContextFactory` (with a `design-time.db` used only for design), so no extra startup project is needed. The database is migrated automatically when the app starts.

If the command fails because `Microsoft.Windows.SDK.NET.dll` or `WinRT.Runtime.dll` cannot be found, copy those DLLs from the `Microsoft.Windows.SDK.NET.Ref` package into Infrastructure's `bin` folder and run the command again with `--no-build`.

## Publishing

```powershell
./build.ps1                      # version 1.0.0
./build.ps1 -Version 1.1.0
./build.ps1 -SkipInstaller       # portable ZIP only
```

The script runs `dotnet test` (it aborts on failure), then `dotnet publish` (win-x64, self-contained, ReadyToRun) into `artifacts/publish`, creates `artifacts/StandFlow-{version}-portable.zip` (includes `portable.txt`) and, if Inno Setup is installed, `artifacts/StandFlow-{version}-setup.exe`. If `ISCC.exe` is missing, the script warns (`winget install JRSoftware.InnoSetup`) and still produces the portable ZIP. The `artifacts/` folder is not versioned.

To regenerate the icon: `./tools/make-icon.ps1`, then commit `src/StandFlow.Desktop/Resources/Assets/standflow.ico`.

## Data and logs

| Mode | Data | Database | Logs |
|---|---|---|---|
| Installed | `%LocalAppData%\StandFlow` | `standflow.db` | `logs\standflow-*.log` |
| Portable (`portable.txt` next to the exe) | `data\` next to the exe | `data\standflow.db` | `data\logs\` |

Logs rotate daily (14 files, 10 MB max). The app runs as a single instance through the mutex `Local\StandFlow.SingleInstance`; its application user model ID (AUMID) is `StandFlow.App`.

## Design

The full design (architecture, data model, timer rules, distribution) is in [docs/superpowers/specs/2026-11-27-standflow-design.md](docs/superpowers/specs/2026-11-27-standflow-design.md) (Spanish). The implementation plan is in `docs/superpowers/plans/`.

## Support the project

If StandFlow is useful to you, you can support its development through [GitHub Sponsors](https://github.com/sponsors/Ferdysd96). The app itself is free.

## License

[MIT](LICENSE) © 2026 Ferdys Durán
