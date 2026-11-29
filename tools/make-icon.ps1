<#
.SYNOPSIS
  Genera la marca de StandFlow: icono multi-tamano (.ico), logo (.png) e imagen de bienvenida (splash.png).
  Logo: cuadrado redondeado verde degradado con la figura de una persona de pie, en blanco.
.EXAMPLE
  ./tools/make-icon.ps1
#>
param(
    [string]$OutputDir = (Join-Path $PSScriptRoot '..\src\StandFlow.Desktop\Resources\Assets')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$sizes = 16, 24, 32, 48, 64, 128, 256

function New-RoundedPath([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

# Dibuja el logo en el cuadrado (x, y, s, s) del lienzo.
function Draw-Logo([System.Drawing.Graphics]$g, [single]$x, [single]$y, [single]$s) {
    $rect = New-Object System.Drawing.RectangleF $x, $y, $s, $s
    $from = [System.Drawing.ColorTranslator]::FromHtml('#22C55E')
    $to = [System.Drawing.ColorTranslator]::FromHtml('#15803D')
    $fill = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, $from, $to, 45.0
    $tile = New-RoundedPath $x $y $s $s ($s * 0.225)
    $g.FillPath($fill, $tile)
    $fill.Dispose(); $tile.Dispose()

    $white = [System.Drawing.Brushes]::White
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), ($s * 0.085)
    $pen.StartCap = 'Round'; $pen.EndCap = 'Round'; $pen.LineJoin = 'Round'
    function P([double]$px, [double]$py) { New-Object System.Drawing.PointF ([single]($x + $s * $px)), ([single]($y + $s * $py)) }

    # Cabeza.
    $hr = $s * 0.078
    $c = P 0.5 0.255
    $g.FillEllipse($white, $c.X - $hr, $c.Y - $hr, $hr * 2, $hr * 2)
    # Brazos abiertos, tronco y piernas.
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((P 0.23 0.40), (P 0.5 0.45), (P 0.77 0.40)))
    $g.DrawLine($pen, (P 0.5 0.45), (P 0.5 0.61))
    $g.DrawLine($pen, (P 0.5 0.60), (P 0.375 0.81))
    $g.DrawLine($pen, (P 0.5 0.60), (P 0.625 0.81))
    $pen.Dispose()
}

function New-Canvas([int]$w, [int]$h) {
    $bmp = New-Object System.Drawing.Bitmap $w, $h, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.TextRenderingHint = 'AntiAliasGridFit'
    $g.Clear([System.Drawing.Color]::Transparent)
    return @{ Bitmap = $bmp; Graphics = $g }
}

function ConvertTo-PngBytes([System.Drawing.Bitmap]$bmp) {
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    return ,$ms.ToArray()
}

New-Item -ItemType Directory -Force $OutputDir | Out-Null

# --- .ico multi-tamano (PNG incrustado) ---
$images = foreach ($sz in $sizes) {
    $cv = New-Canvas $sz $sz
    Draw-Logo $cv.Graphics 0 0 $sz
    $cv.Graphics.Dispose()
    $bytes = ConvertTo-PngBytes $cv.Bitmap
    $cv.Bitmap.Dispose()
    ,$bytes
}
$icoPath = Join-Path $OutputDir 'standflow.ico'
$fs = [System.IO.File]::Create($icoPath)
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
Write-Host "Icono generado: $icoPath"

# --- logo.png (256 px, para la interfaz) ---
$cv = New-Canvas 256 256
Draw-Logo $cv.Graphics 0 0 256
$cv.Graphics.Dispose()
$logoPath = Join-Path $OutputDir 'logo.png'
$cv.Bitmap.Save($logoPath, [System.Drawing.Imaging.ImageFormat]::Png)
$cv.Bitmap.Dispose()
Write-Host "Logo generado: $logoPath"

# --- Logos del paquete MSIX (Assets del manifiesto) ---
foreach ($tile in @(
        @{ Name = 'StoreLogo.png'; Size = 50 },
        @{ Name = 'Square44x44Logo.png'; Size = 44 },
        @{ Name = 'Square150x150Logo.png'; Size = 150 })) {
    $cv = New-Canvas $tile.Size $tile.Size
    Draw-Logo $cv.Graphics 0 0 $tile.Size
    $cv.Graphics.Dispose()
    $cv.Bitmap.Save((Join-Path $OutputDir $tile.Name), [System.Drawing.Imaging.ImageFormat]::Png)
    $cv.Bitmap.Dispose()
    Write-Host "Logo de paquete generado: $($tile.Name)"
}

# --- Logo para la ficha de Partner Center (300x300, fuera del paquete) ---
$storeDir = Join-Path $PSScriptRoot '..\store'
New-Item -ItemType Directory -Force $storeDir | Out-Null
$cv = New-Canvas 300 300
Draw-Logo $cv.Graphics 0 0 300
$cv.Graphics.Dispose()
$storePath = Join-Path $storeDir 'store-logo-300.png'
$cv.Bitmap.Save($storePath, [System.Drawing.Imaging.ImageFormat]::Png)
$cv.Bitmap.Dispose()
Write-Host "Logo de ficha generado: $storePath"

# --- splash.png: tarjeta oscura con logo, nombre y lema (se muestra al abrir la app) ---
$sw = 520; $sh = 300
$cv = New-Canvas $sw $sh
$g = $cv.Graphics
$card = New-RoundedPath 0.5 0.5 ($sw - 1) ($sh - 1) 26
$bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.RectangleF 0, 0, $sw, $sh), ([System.Drawing.ColorTranslator]::FromHtml('#0F1A2E')), ([System.Drawing.ColorTranslator]::FromHtml('#0A111F')), 60.0
$g.FillPath($bg, $card)
$border = New-Object System.Drawing.Pen ([System.Drawing.ColorTranslator]::FromHtml('#1B2A45')), 1.5
$g.DrawPath($border, $card)
$bg.Dispose(); $border.Dispose(); $card.Dispose()

$logoSize = 104
Draw-Logo $g (($sw - $logoSize) / 2) 52 $logoSize

$center = New-Object System.Drawing.StringFormat
$center.Alignment = 'Center'
$title = New-Object System.Drawing.Font 'Segoe UI Semibold', 30, ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Pixel)
$sub = New-Object System.Drawing.Font 'Segoe UI', 15, ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Pixel)
$g.DrawString('StandFlow', $title, [System.Drawing.Brushes]::White, (New-Object System.Drawing.RectangleF 0, 176, $sw, 44), $center)
$muted = New-Object System.Drawing.SolidBrush ([System.Drawing.ColorTranslator]::FromHtml('#8FA1BF'))
$g.DrawString('Standing Desk Manager', $sub, $muted, (New-Object System.Drawing.RectangleF 0, 222, $sw, 26), $center)
$muted.Dispose(); $title.Dispose(); $sub.Dispose(); $center.Dispose()
$g.Dispose()
$splashPath = Join-Path $OutputDir 'splash.png'
$cv.Bitmap.Save($splashPath, [System.Drawing.Imaging.ImageFormat]::Png)
$cv.Bitmap.Dispose()
Write-Host "Splash generado: $splashPath"
