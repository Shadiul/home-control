# Builds everything a release ships into a folder (out\ unless -Out says another):
#
#   HomeControl-<version>-setup-x64.exe      installer (needs Inno Setup 6.6 or later)
#   HomeControl-<version>-portable-x64.zip   the same app as a folder, to run without installing
#   SHA256SUMS.txt
#
# Usage: powershell -ExecutionPolicy Bypass -File installer\package.ps1 [-Version 2.9.0] [-Out <folder>] [-SkipInstaller]
param([string]$Version, [string]$Out, [switch]$SkipInstaller)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent

if (-not $Version) { $Version = ([xml](Get-Content (Join-Path $root 'native\HomeControl.csproj'))).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1 }
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "`"$Version`" isn't a version like 2.9.0." }
if (-not $Out) { $Out = Join-Path $root 'out' }
$Out = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out)
New-Item -ItemType Directory -Force $Out | Out-Null
Write-Output "Packaging Home Control $Version"

$iscc = $null
if (-not $SkipInstaller) {
    $iscc = @((Get-Command iscc -ErrorAction SilentlyContinue).Source, "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
              "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe") | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
    if (-not $iscc) { throw 'Inno Setup 6 not found. Get it from jrsoftware.org, or pass -SkipInstaller for the portable zip only.' }
}

& (Join-Path $root 'native\build.ps1') -Version $Version
if ($LASTEXITCODE) { exit $LASTEXITCODE }
$app = Join-Path $env:LOCALAPPDATA 'Temp\HomeControlBuild\publish'

$setup = Join-Path $Out "HomeControl-$Version-setup-x64.exe"
$zip = Join-Path $Out "HomeControl-$Version-portable-x64.zip"
foreach ($f in $setup, $zip, (Join-Path $Out 'SHA256SUMS.txt')) { if (Test-Path $f) { Remove-Item $f } }

Compress-Archive (Join-Path $app '*') $zip -CompressionLevel Optimal
if ($iscc) {
    & $iscc /Qp "/DAppVersion=$Version" "/DSourceDir=$app" "/DOutputDir=$Out" (Join-Path $PSScriptRoot 'HomeControl.iss')
    if ($LASTEXITCODE) { throw 'Inno Setup failed.' }
}

$files = @($setup, $zip) | Where-Object { Test-Path $_ } | Get-Item
# Plain line feeds, so "sha256sum -c" can read it.
$sums = $files | ForEach-Object { "$((Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower())  $($_.Name)`n" }
[IO.File]::WriteAllText((Join-Path $Out 'SHA256SUMS.txt'), -join $sums)
$files | ForEach-Object { '{0,8:N1} MB  {1}' -f ($_.Length / 1MB), $_.FullName }
