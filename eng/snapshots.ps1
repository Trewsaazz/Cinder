<#
.SYNOPSIS
    Renders Cinder's screens to PNG for design review (docs/snapshots.md).

.EXAMPLE
    ./eng/snapshots.ps1
    ./eng/snapshots.ps1 -Themes all
    ./eng/snapshots.ps1 -Themes Forge,Obsidian -Screen MainWindow

    Build first (dotnet build Cinder.slnx). The images go to artifacts/snapshots/<Theme>/<screen>.png.
#>
param(
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Debug',
    # Theme names, or "all". Default: Forge and Ignition.
    [string[]] $Themes,
    # Part of a test name in tests/Cinder.App.Tests/Snapshots/ScreenSnapshots.cs, e.g. "MainWindow".
    [string] $Screen
)

$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root "tests/Cinder.App.Tests/bin/$Configuration/net10.0-windows/Cinder.App.Tests.exe"
if (-not (Test-Path $exe)) {
    Write-Host "App tests not found at $exe. Build the solution first."
    exit 1
}

$previousThemes = $env:CINDER_SNAPSHOT_THEMES
if ($Themes) { $env:CINDER_SNAPSHOT_THEMES = $Themes -join ',' }

$arguments = @('--filter-trait', 'Category=Snapshots')
if ($Screen) { $arguments += @('--filter-method', "*$Screen*") }

try {
    & $exe @arguments
    $code = $LASTEXITCODE
}
finally {
    $env:CINDER_SNAPSHOT_THEMES = $previousThemes
}

Write-Host "Snapshots: $(Join-Path $root 'artifacts/snapshots')"
exit $code
