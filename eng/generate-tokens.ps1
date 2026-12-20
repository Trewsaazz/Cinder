<#
.SYNOPSIS
    Regenerates the palettes and Metrics.xaml in src/Cinder.App/Theming from design-tokens.json.

.DESCRIPTION
    design-tokens.json is the single source of the look: one entry per theme (seven seed colours and optional
    overrides) and the shared sizes. src/Cinder.DesignTokens derives each theme's whole palette from its
    seeds (docs/theme.md, section 4) and writes Theming/Palettes/<Name>.xaml and Theming/Metrics.xaml. Run it
    after editing the JSON and commit the result; a test fails if the committed files are out of date.

.EXAMPLE
    ./eng/generate-tokens.ps1            # write the files
    ./eng/generate-tokens.ps1 -Check     # only list files that differ (exit code 1 if any)
    ./eng/generate-tokens.ps1 -Report    # contrast failures and how far the derived colours are from the used ones
#>
[CmdletBinding()]
param(
    [switch] $Check,
    [switch] $Report
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src/Cinder.DesignTokens/Cinder.DesignTokens.csproj'

$arguments = @()
if ($Check) { $arguments += '--check' }
if ($Report) { $arguments += '--report' }

dotnet run --project $project -c Release -p:Platform=x64 --nologo -v:q -- @arguments
exit $LASTEXITCODE
