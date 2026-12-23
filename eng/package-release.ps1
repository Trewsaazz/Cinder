[CmdletBinding()]
param(
    [string]$IdentityName,
    [string]$Publisher,
    [string]$PublisherDisplayName,
    [switch]$LocalTestIdentity
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repo 'src\Cinder.App\Cinder.App.csproj'
if ($LocalTestIdentity) {
    $IdentityName = 'Cinder.LocalValidation'
    $Publisher = 'CN=Cinder Local Validation'
    $PublisherDisplayName = 'Cinder Local Validation'
} elseif (!$IdentityName -or !$Publisher -or !$PublisherDisplayName) {
    throw 'Supply the three Partner Center identity values or use -LocalTestIdentity for unsigned local validation.'
}

$version = ([xml](Get-Content $project -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$packageVersion = [version]$version
$numericVersion = '{0}.{1}.{2}.0' -f $packageVersion.Major, $packageVersion.Minor, $packageVersion.Build
$work = Join-Path $repo "artifacts\release\$version-$(Get-Date -Format yyyyMMdd-HHmmss)"
$stage = Join-Path $work 'publish'
New-Item -ItemType Directory -Path $stage -Force | Out-Null
$env:Path = "$env:USERPROFILE\.cargo\bin;$env:Path"
& dotnet publish $project -c Release -r win-x64 --self-contained true -p:CinderLicensedRelease=true -p:DebugType=None -o $stage
if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
foreach ($required in 'Cinder.exe','cinder_core.dll','es\Cinder.resources.dll','hostfxr.dll','BouncyCastle.Cryptography.dll','licenses\BouncyCastle\LICENSE.md') {
    if (!(Test-Path (Join-Path $stage $required))) { throw "Missing $required in publish output." }
}

$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (!$iscc) { throw 'Install Inno Setup 6.' }
& $iscc "/DAppVersion=$version" "/DRepoDir=$repo" "/DStageDir=$stage" "/DOutputDir=$work" (Join-Path $PSScriptRoot 'installer\Cinder.iss')
if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }

$sdk = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin" -Directory |
    Where-Object { Test-Path (Join-Path $_.FullName 'x64\makeappx.exe') } |
    Sort-Object Name -Descending | Select-Object -First 1
if (!$sdk) { throw 'Install the Windows SDK.' }
$packageStage = Join-Path $work 'msix'
Copy-Item -LiteralPath $stage -Destination $packageStage -Recurse
$assetPath = Join-Path $packageStage 'Assets'
New-Item -ItemType Directory -Path $assetPath -Force | Out-Null
Copy-Item (Join-Path $repo 'logos\MicrosoftStore\Package\*.png') -Destination $assetPath
$manifest = Get-Content (Join-Path $PSScriptRoot 'msix\AppxManifest.template.xml') -Raw
$manifest = $manifest.Replace('{{IdentityName}}', [Security.SecurityElement]::Escape($IdentityName)).
    Replace('{{Publisher}}', [Security.SecurityElement]::Escape($Publisher)).
    Replace('{{PublisherDisplayName}}', [Security.SecurityElement]::Escape($PublisherDisplayName)).
    Replace('{{Version}}', $numericVersion)
$manifestPath = Join-Path $packageStage 'AppxManifest.xml'
[IO.File]::WriteAllText($manifestPath, $manifest, [Text.UTF8Encoding]::new($false))
$makepri = Join-Path $sdk.FullName 'x64\makepri.exe'
$pri = Join-Path $packageStage 'resources.pri'
$assetList = Join-Path $packageStage 'visual-assets.resfiles'
try {
    Get-ChildItem -LiteralPath $assetPath -File -Filter '*.png' |
        ForEach-Object { 'Assets\' + $_.Name } | Set-Content -LiteralPath $assetList -Encoding utf8
    & $makepri new /pr $packageStage /cf (Join-Path $PSScriptRoot 'msix\priconfig.xml') /mn $manifestPath /of $pri /o
    if ($LASTEXITCODE -ne 0 -or !(Test-Path $pri)) { throw 'MakePri failed.' }
} finally {
    if (Test-Path -LiteralPath $assetList) { Remove-Item -LiteralPath $assetList }
}
$priDump = Join-Path $work 'resources.xml'
& $makepri dump /if $pri /of $priDump /dt detailed /o
if ($LASTEXITCODE -ne 0) { throw 'MakePri resource verification failed.' }
$index = [xml](Get-Content -LiteralPath $priDump -Raw)
foreach ($logo in 'Square44x44Logo','Square150x150Logo','StoreLogo') {
    if (!$index.SelectSingleNode("//NamedResource[@uri='ms-resource://$IdentityName/Files/Assets/$logo.png']")) {
        throw "The package resource index is missing $logo."
    }
}
$label = if ($LocalTestIdentity) { 'local-validation' } else { 'store' }
$packagePath = Join-Path $work "Cinder-${numericVersion}-x64-$label.msix"
& (Join-Path $sdk.FullName 'x64\makeappx.exe') pack /d $packageStage /p $packagePath /o
if ($LASTEXITCODE -ne 0) { throw 'MSIX packing failed.' }
Get-ChildItem -LiteralPath $work -File | Where-Object Extension -in '.exe','.msix' | Get-FileHash -Algorithm SHA256 |
    ForEach-Object { "$($_.Hash.ToLowerInvariant())  $(Split-Path -Leaf $_.Path)" } |
    Set-Content -LiteralPath (Join-Path $work 'SHA256SUMS.txt') -Encoding ascii
Write-Host "Release artifacts: $work"
