<#
.SYNOPSIS
    Regenerates src/Cinder.App/Theming/Icons.xaml from the Lucide SVGs in third_party/lucide/icons.

.DESCRIPTION
    Each SVG becomes one Geometry resource, keyed "Icon." plus its file name in PascalCase
    (chevron-right.svg -> Icon.ChevronRight). Lucide icons are 24 x 24 strokes; the Icon control
    scales them and draws the stroke. To add an icon, copy its SVG from the Lucide release listed in
    third_party/lucide/README.md into that folder and run this script.

    SVG path data is normalised for WPF's path syntax, which does not accept arc flags written
    without separators ("a2 2 0 001.77-1.06"); circle, ellipse, rect, line, polyline and polygon
    elements are converted to paths.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$iconDirectory = Join-Path $root 'third_party/lucide/icons'
$outputFile = Join-Path $root 'src/Cinder.App/Theming/Icons.xaml'
$culture = [System.Globalization.CultureInfo]::InvariantCulture

function Format-Number([double] $value) {
    $value.ToString('0.####', $culture)
}

# Rewrites SVG path data with every number separated, so WPF can parse it.
function ConvertTo-WpfPathData([string] $data) {
    $parameterCounts = @{ M = 2; L = 2; H = 1; V = 1; C = 6; S = 4; Q = 4; T = 2; A = 7; Z = 0 }
    $output = New-Object System.Text.StringBuilder
    $i = 0
    $command = $null
    $index = 0

    while ($i -lt $data.Length) {
        $c = $data[$i]
        if ([char]::IsWhiteSpace($c) -or $c -eq ',') { $i++; continue }

        if ([char]::IsLetter($c)) {
            $command = $c
            # A path's first moveto is absolute even when written "m" (the pairs after it stay
            # relative). Every <path> starts a new figure in the combined geometry, so write "M".
            $written = if ($output.Length -eq 0 -and $c -ceq 'm') { 'M' } else { $c }
            $index = 0
            [void]$output.Append(' ').Append($written)
            $i++
            if ([char]::ToUpperInvariant($c) -eq 'Z') { $command = $null }
            continue
        }

        if ($null -eq $command) { throw "Number without a command at $i in '$data'" }

        # Pairs after a moveto are lines (relative after "m"). Say so, rather than rely on WPF
        # reading the implicit command the same way SVG does.
        if ($index -eq 2 -and ($command -ceq 'M' -or $command -ceq 'm')) {
            $command = if ($command -ceq 'M') { 'L' } else { 'l' }
            $index = 0
            [void]$output.Append(' ').Append($command)
        }
        $upper = [char]::ToUpperInvariant($command)
        $position = $index % $parameterCounts[[string]$upper]

        if ($upper -eq 'A' -and ($position -eq 3 -or $position -eq 4)) {
            # Arc flags are a single 0 or 1, possibly glued to what follows.
            [void]$output.Append(' ').Append($c)
            $i++
        }
        else {
            $match = [regex]::Match($data.Substring($i), '^[-+]?(\d*\.\d+|\d+\.?\d*)([eE][-+]?\d+)?')
            if (-not $match.Success) { throw "Unexpected '$c' at $i in '$data'" }
            [void]$output.Append(' ').Append($match.Value)
            $i += $match.Length
        }
        $index++
    }

    $output.ToString().Trim()
}

function Get-Number($element, [string] $name, [double] $default = 0) {
    $value = $element.GetAttribute($name)
    if ([string]::IsNullOrEmpty($value)) { return $default }
    [double]::Parse($value, $culture)
}

function ConvertTo-PathData($element) {
    switch ($element.LocalName) {
        'path' { return ConvertTo-WpfPathData $element.GetAttribute('d') }
        'circle' {
            $cx = Get-Number $element 'cx'; $cy = Get-Number $element 'cy'; $r = Get-Number $element 'r'
            return "M $(Format-Number ($cx - $r)) $(Format-Number $cy) a $(Format-Number $r) $(Format-Number $r) 0 1 0 $(Format-Number (2 * $r)) 0 a $(Format-Number $r) $(Format-Number $r) 0 1 0 $(Format-Number (-2 * $r)) 0 Z"
        }
        'ellipse' {
            $cx = Get-Number $element 'cx'; $cy = Get-Number $element 'cy'; $rx = Get-Number $element 'rx'; $ry = Get-Number $element 'ry'
            return "M $(Format-Number ($cx - $rx)) $(Format-Number $cy) a $(Format-Number $rx) $(Format-Number $ry) 0 1 0 $(Format-Number (2 * $rx)) 0 a $(Format-Number $rx) $(Format-Number $ry) 0 1 0 $(Format-Number (-2 * $rx)) 0 Z"
        }
        'rect' {
            $x = Get-Number $element 'x'; $y = Get-Number $element 'y'
            $w = Get-Number $element 'width'; $h = Get-Number $element 'height'
            $rx = Get-Number $element 'rx'; $ry = Get-Number $element 'ry' $rx
            if ($rx -eq 0) {
                return "M $(Format-Number $x) $(Format-Number $y) h $(Format-Number $w) v $(Format-Number $h) h $(Format-Number (-$w)) Z"
            }
            $arcX = Format-Number $rx; $arcY = Format-Number $ry
            return ("M $(Format-Number ($x + $rx)) $(Format-Number $y) H $(Format-Number ($x + $w - $rx)) " +
                "A $arcX $arcY 0 0 1 $(Format-Number ($x + $w)) $(Format-Number ($y + $ry)) V $(Format-Number ($y + $h - $ry)) " +
                "A $arcX $arcY 0 0 1 $(Format-Number ($x + $w - $rx)) $(Format-Number ($y + $h)) H $(Format-Number ($x + $rx)) " +
                "A $arcX $arcY 0 0 1 $(Format-Number $x) $(Format-Number ($y + $h - $ry)) V $(Format-Number ($y + $ry)) " +
                "A $arcX $arcY 0 0 1 $(Format-Number ($x + $rx)) $(Format-Number $y) Z")
        }
        'line' {
            return "M $(Format-Number (Get-Number $element 'x1')) $(Format-Number (Get-Number $element 'y1')) L $(Format-Number (Get-Number $element 'x2')) $(Format-Number (Get-Number $element 'y2'))"
        }
        { $_ -in 'polyline', 'polygon' } {
            $points = ($element.GetAttribute('points').Trim() -split '[\s,]+') | ForEach-Object { Format-Number ([double]::Parse($_, $culture)) }
            $pairs = for ($p = 0; $p -lt $points.Count; $p += 2) { "$($points[$p]) $($points[$p + 1])" }
            $path = "M " + ($pairs -join ' L ')
            if ($element.LocalName -eq 'polygon') { $path += ' Z' }
            return $path
        }
        default { throw "Unsupported SVG element <$($element.LocalName)>" }
    }
}

function ConvertTo-PascalCase([string] $name) {
    ($name -split '-' | ForEach-Object { $_.Substring(0, 1).ToUpperInvariant() + $_.Substring(1) }) -join ''
}

$entries = foreach ($file in Get-ChildItem $iconDirectory -Filter '*.svg' | Sort-Object Name) {
    [xml]$svg = Get-Content -Raw $file.FullName
    $figures = foreach ($element in $svg.svg.ChildNodes) {
        if ($element.NodeType -eq 'Element') { ConvertTo-PathData $element }
    }
    $key = 'Icon.' + (ConvertTo-PascalCase $file.BaseName)
    "    <!-- $($file.Name) -->`r`n    <Geometry x:Key=""$key"">$($figures -join ' ')</Geometry>"
}

$header = @'
<!--
    Generated by eng/generate-icons.ps1 from the Lucide icons in third_party/lucide/icons (ISC
    licence). Do not edit by hand: add or remove SVG files there and run the script again.
    Each geometry is a 24 x 24 Lucide stroke drawing; show it with the Icon control:
        <theming:Icon Glyph="{DynamicResource Icon.Database}" />
-->
<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">

'@ -replace "`r?`n", "`r`n"

$content = $header + ($entries -join "`r`n`r`n") + "`r`n`r`n</ResourceDictionary>`r`n"
[System.IO.File]::WriteAllText($outputFile, $content, (New-Object System.Text.UTF8Encoding $false))
Write-Host "Wrote $(@($entries).Count) icons to $outputFile"
