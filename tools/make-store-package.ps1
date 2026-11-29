<#
.SYNOPSIS
  Genera el paquete MSIX de StandFlow para Microsoft Store (artifacts\store\StandFlow-<version>.msix).
.DESCRIPTION
  Publica la app (self-contained, win-x64), copia el manifiesto y los logos del paquete, y empaqueta con makeappx.
  makeappx se toma del paquete NuGet Microsoft.Windows.SDK.BuildTools (no hace falta instalar el Windows SDK).
  Los valores de identidad salen de Partner Center: "Identidad del producto" de tu app reservada.
.PARAMETER IdentityName
  Package/Identity/Name (p. ej. "12345Ferdys.StandFlow").
.PARAMETER Publisher
  Package/Identity/Publisher (empieza con "CN=").
.PARAMETER PublisherDisplayName
  Package/Properties/PublisherDisplayName (nombre que ve el usuario en la tienda).
.PARAMETER Version
  Versión de 4 partes (a.b.c.d).
.PARAMETER PfxPath
  Opcional: certificado .pfx para firmar. Para subir a Partner Center no es obligatorio.
.EXAMPLE
  ./tools/make-store-package.ps1 -IdentityName "12345Ferdys.StandFlow" -Publisher "CN=ABC-123" -PublisherDisplayName "Ferdys" -Version 1.0.0.0
#>
param(
    [string]$IdentityName,
    [string]$Publisher,
    [string]$PublisherDisplayName,
    [ValidatePattern('^\d+\.\d+\.\d+\.\d+$')]
    [string]$Version = '1.0.0.0',
    [string]$PfxPath,
    [string]$PfxPassword
)
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')

function Invoke-Step([string]$Name, [scriptblock]$Action) {
    Write-Host "==> $Name" -ForegroundColor Cyan
    & $Action
    if ($LASTEXITCODE -ne 0) { throw "Fallo en '$Name' (codigo $LASTEXITCODE)." }
}

# --- Herramientas MSIX (makeappx / signtool) desde NuGet ---
# Fuera del repo a propósito: el repo usa administración central de paquetes (Directory.Packages.props).
$tools = Join-Path $env:TEMP 'StandFlow-sdk-tools'
$sdkVersion = '10.0.26100.1742'

function Find-MakeAppx {
    # Las referencias NuGet se restauran en la caché global de paquetes.
    $global = (dotnet nuget locals global-packages --list) -replace '^global-packages:\s*', ''
    $root = Join-Path $global 'microsoft.windows.sdk.buildtools'
    if (-not (Test-Path $root)) { return $null }
    Get-ChildItem $root -Recurse -Filter makeappx.exe |
        Where-Object { $_.FullName -match '\\x64\\' } | Select-Object -First 1
}

$makeappx = Find-MakeAppx
if (-not $makeappx) {
    Write-Host '==> Descargando herramientas MSIX (Microsoft.Windows.SDK.BuildTools)' -ForegroundColor Cyan
    New-Item -ItemType Directory -Force $tools | Out-Null
    Set-Content -Path (Join-Path $tools 'sdktools.csproj') -Encoding UTF8 -Value @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0-windows10.0.19041.0</TargetFramework></PropertyGroup>
  <ItemGroup><PackageReference Include="Microsoft.Windows.SDK.BuildTools" Version="$sdkVersion" /></ItemGroup>
</Project>
"@
    Invoke-Step 'restore herramientas' { dotnet restore (Join-Path $tools 'sdktools.csproj') }
    $makeappx = Find-MakeAppx
}
if (-not $makeappx) { throw 'No se encontro makeappx.exe (x64) en Microsoft.Windows.SDK.BuildTools.' }
$signtool = Join-Path $makeappx.DirectoryName 'signtool.exe'
Write-Host "makeappx: $($makeappx.FullName)"

# --- Publicar la app (Release, self-contained, como build.ps1) ---
$layout = Join-Path $PWD 'artifacts\store-layout'
if (Test-Path $layout) { Remove-Item $layout -Recurse -Force }
# BaseOutputPath fuera de bin\: una instancia de StandFlow abierta desde bin\ bloquearía la copia.
$binTemp = Join-Path $env:TEMP 'StandFlow-store-bin\'
Invoke-Step 'dotnet publish (Release)' {
    dotnet publish src/StandFlow.Desktop -c Release -r win-x64 --self-contained -p:PublishReadyToRun=true `
        "-p:BaseOutputPath=$binTemp" -o $layout
}

# --- Manifiesto y logos ---
$manifest = Get-Content installer\Package.appxmanifest -Raw -Encoding UTF8
$placeholders = $false
if (-not $IdentityName) { $IdentityName = 'REEMPLAZAR-IDENTITY-NAME'; $placeholders = $true }
if (-not $Publisher) { $Publisher = 'CN=REEMPLAZAR-PUBLISHER'; $placeholders = $true }
if (-not $PublisherDisplayName) { $PublisherDisplayName = 'REEMPLAZAR-PUBLISHER-DISPLAY-NAME'; $placeholders = $true }
$manifest = $manifest.Replace('REEMPLAZAR-IDENTITY-NAME', $IdentityName)
$manifest = $manifest.Replace('CN=REEMPLAZAR-PUBLISHER', $Publisher)
$manifest = $manifest.Replace('REEMPLAZAR-PUBLISHER-DISPLAY-NAME', $PublisherDisplayName)
$manifest = $manifest.Replace('Version="1.0.0.0"', "Version=`"$Version`"")
[System.IO.File]::WriteAllText((Join-Path $layout 'AppxManifest.xml'), $manifest, (New-Object System.Text.UTF8Encoding $false))

$assets = Join-Path $layout 'Resources\Assets'
New-Item -ItemType Directory -Force $assets | Out-Null
foreach ($logo in 'StoreLogo.png', 'Square44x44Logo.png', 'Square150x150Logo.png', 'Wide310x150Logo.png') {
    Copy-Item (Join-Path $PWD "src\StandFlow.Desktop\Resources\Assets\$logo") $assets
}

# --- Empaquetar ---
$out = Join-Path $PWD 'artifacts\store'
New-Item -ItemType Directory -Force $out | Out-Null
$msix = Join-Path $out "StandFlow-$Version.msix"
Invoke-Step 'makeappx pack' { & $makeappx.FullName pack /d $layout /p $msix /o }

if ($PfxPath) {
    Invoke-Step 'signtool sign' {
        & $signtool sign /fd SHA256 /f $PfxPath /p $PfxPassword $msix
    }
}

Write-Host "Creado: $msix" -ForegroundColor Green
if ($placeholders) {
    Write-Warning 'Faltan datos de Partner Center: el paquete tiene marcadores REEMPLAZAR-*. No lo subas asi.'
}
