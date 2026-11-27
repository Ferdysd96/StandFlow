<#
.SYNOPSIS
  Genera el icono multi-tamano de StandFlow (silueta de escritorio de pie sobre fondo verde).
.EXAMPLE
  ./tools/make-icon.ps1
#>
param(
    [string]$Output = (Join-Path $PSScriptRoot '..\src\StandFlow.Desktop\Resources\Assets\standflow.ico')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$sizes = 16, 24, 32, 48, 64, 256

function New-IconPng([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)
    $s = [single]$size
    $green = [System.Drawing.ColorTranslator]::FromHtml('#1E9E5A')
    $white = [System.Drawing.Brushes]::White

    # Fondo: cuadrado redondeado verde.
    $r = $s * 0.22
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $path.AddArc(0, 0, $d, $d, 180, 90)
    $path.AddArc($s - $d, 0, $d, $d, 270, 90)
    $path.AddArc($s - $d, $s - $d, $d, $d, 0, 90)
    $path.AddArc(0, $s - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    $brush = New-Object System.Drawing.SolidBrush $green
    $g.FillPath($brush, $path)
    $brush.Dispose()
    $path.Dispose()

    # Silueta: tablero del escritorio, columna central y base.
    $g.FillRectangle($white, $s * 0.18, $s * 0.28, $s * 0.64, $s * 0.09)   # tablero
    $g.FillRectangle($white, $s * 0.455, $s * 0.37, $s * 0.09, $s * 0.40)  # columna
    $g.FillRectangle($white, $s * 0.28, $s * 0.74, $s * 0.44, $s * 0.07)   # base
    $g.Dispose()

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    return ,$ms.ToArray()
}

$images = foreach ($sz in $sizes) { ,(New-IconPng $sz) }

$dir = Split-Path -Parent $Output
New-Item -ItemType Directory -Force $dir | Out-Null
$fs = [System.IO.File]::Create($Output)
$w = New-Object System.IO.BinaryWriter $fs
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]
    $dim = if ($sz -ge 256) { 0 } else { $sz }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$images[$i].Length); $w.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($img in $images) { $w.Write($img) }
$w.Flush(); $w.Close()
Write-Host "Icono generado: $Output"
