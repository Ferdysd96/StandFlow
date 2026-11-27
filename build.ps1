<#
.SYNOPSIS
  Pruebas, publicacion self-contained, ZIP portable e instalador (Inno Setup) de StandFlow.
.EXAMPLE
  ./build.ps1 -Version 1.0.0
  ./build.ps1 -SkipInstaller
#>
param(
    [string]$Version = '1.0.0',
    [switch]$SkipInstaller
)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

function Invoke-Step([string]$Name, [scriptblock]$Action) {
    Write-Host "==> $Name" -ForegroundColor Cyan
    & $Action
    if ($LASTEXITCODE -ne 0) { throw "Fallo en '$Name' (codigo $LASTEXITCODE)." }
}

Invoke-Step 'dotnet test' { dotnet test StandFlow.slnx -c Release }

$artifacts = Join-Path $PSScriptRoot 'artifacts'
$publish = Join-Path $artifacts 'publish'
if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
New-Item -ItemType Directory -Force $artifacts | Out-Null

Invoke-Step 'dotnet publish' {
    dotnet publish src/StandFlow.Desktop -c Release -r win-x64 --self-contained `
        -p:PublishReadyToRun=true -p:Version=$Version -o $publish
}

# ZIP portable: el archivo portable.txt junto al exe activa el modo portable (datos en .\data).
$zip = Join-Path $artifacts "StandFlow-$Version-portable.zip"
$stage = Join-Path $artifacts 'portable-stage'
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
if (Test-Path $zip) { Remove-Item $zip -Force }
Copy-Item $publish $stage -Recurse
Set-Content -Path (Join-Path $stage 'portable.txt') -Value 'Modo portable: los datos se guardan en la carpeta data junto a StandFlow.exe.' -Encoding UTF8
Write-Host "==> ZIP portable" -ForegroundColor Cyan
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
Remove-Item $stage -Recurse -Force
Write-Host "Creado: $zip" -ForegroundColor Green

if ($SkipInstaller) {
    Write-Host 'Instalador omitido (-SkipInstaller).' -ForegroundColor Yellow
    return
}

$candidates = @(
    (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
    (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
    (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')
)
$iscc = $candidates | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
if (-not $iscc) {
    Write-Warning 'No se encontro ISCC.exe: no se genero el instalador (el ZIP portable si).'
    Write-Host 'Instala Inno Setup: winget install JRSoftware.InnoSetup' -ForegroundColor Yellow
    return
}

Invoke-Step 'Inno Setup' {
    & $iscc "/DAppVersion=$Version" "/DPublishDir=$publish" "/DOutputDir=$artifacts" (Join-Path $PSScriptRoot 'installer\StandFlow.iss')
}
Write-Host "Creado: $(Join-Path $artifacts "StandFlow-$Version-setup.exe")" -ForegroundColor Green
