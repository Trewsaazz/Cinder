<#
.SYNOPSIS
    Builds Release and explicitly runs the 10 GiB log viewer benchmark. The fixture is temporary;
    the JSON report is written under artifacts/performance. Regular app tests skip the benchmark.
#>
param([string] $ResultPath)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if (-not $ResultPath) { $ResultPath = Join-Path $repo 'artifacts/performance/10gib.json' }
$ResultPath = [IO.Path]::GetFullPath($ResultPath)
$oldResult = $env:CINDER_BENCHMARK_RESULT
try {
    $env:CINDER_BENCHMARK_RESULT = $ResultPath
    dotnet build (Join-Path $repo 'Cinder.slnx') -c Release
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    $testExe = Join-Path $repo 'tests/Cinder.App.Tests/bin/Release/net10.0-windows/Cinder.App.Tests.exe'
    & $testExe --explicit only --filter-class '*PerformanceTests'
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    Get-Content -LiteralPath $ResultPath
}
finally { $env:CINDER_BENCHMARK_RESULT = $oldResult }
