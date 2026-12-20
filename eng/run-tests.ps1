<#
.SYNOPSIS
    Runs every Cinder test suite against an existing build: the Rust core's `cargo test` and the app tests.

.EXAMPLE
    ./eng/run-tests.ps1 -Configuration Debug

    Build first (dotnet build Cinder.slnx -c Debug). Exits non-zero if any suite fails. On GitHub Actions,
    failures are also reported as annotations. Snapshot tests are skipped unless -IncludeSnapshots.
#>
param(
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Debug',
    [switch] $IncludeSnapshots
)

$root = Split-Path -Parent $PSScriptRoot
$onCi = $env:GITHUB_ACTIONS -eq 'true'

$appTests = Join-Path $root "tests/Cinder.App.Tests/bin/$Configuration/net10.0-windows/Cinder.App.Tests.exe"
$appArgs = if ($IncludeSnapshots) { @() } else { @('--filter-not-trait', 'Category=Snapshots') }
$cargoArgs = @('test', '--manifest-path', (Join-Path $root 'Cargo.toml'))
if ($Configuration -eq 'Release') { $cargoArgs += '--release' }

$suites = @(
    @{ Name = 'Core (cargo)'; Exe = 'cargo'; Args = $cargoArgs }
    @{ Name = 'App'; Exe = $appTests; Args = $appArgs }
)

$failed = @()
foreach ($suite in $suites) {
    if ($suite.Exe -ne 'cargo' -and -not (Test-Path $suite.Exe)) {
        Write-Host "$($suite.Name) tests not found at $($suite.Exe). Build the solution first."
        if ($onCi) { Write-Host "::error title=$($suite.Name) tests::Test executable not found: $($suite.Exe)" }
        exit 1
    }

    if ($onCi) { Write-Host "::group::$($suite.Name) tests" } else { Write-Host "== $($suite.Name) tests" }
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $suiteArgs = $suite.Args
    $output = & $suite.Exe @suiteArgs 2>&1 | ForEach-Object { "$_" }
    $exitCode = $LASTEXITCODE
    $sw.Stop()
    $output | Write-Host
    Write-Host "== $($suite.Name) tests finished in $([math]::Round($sw.Elapsed.TotalSeconds, 1))s (exit $exitCode)"
    if ($onCi) { Write-Host '::endgroup::' }

    if ($exitCode -ne 0) {
        $failed += $suite.Name
        if ($onCi) {
            $output | Where-Object { $_.Trim() } | Select-Object -Last 40 |
                ForEach-Object { Write-Host "::error title=$($suite.Name) tests::$_" }
        }
    }
}

if ($failed) {
    Write-Host "Failed suites: $($failed -join ', ')"
    exit 1
}

Write-Host 'All test suites passed.'
