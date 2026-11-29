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
Write-Host "OK: $(@($values.PSObject.Properties).Count) clave(s) en $resx"
