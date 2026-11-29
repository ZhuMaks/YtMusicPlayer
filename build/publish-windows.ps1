<#
  Builds the Windows release of YtMusicPlayer:
    artifacts\YtMusicPlayer-<version>-Setup.exe   installer (Inno Setup)
    artifacts\YtMusicPlayer-<version>-win-x64.zip portable copy (unzip and run)

  The app is self-contained (the .NET runtime and the Windows App SDK are inside, nothing else to
  install) and compiled ahead of time (ReadyToRun) so it starts faster.

  Needs the .NET 10 SDK with the MAUI workload, and Inno Setup 6 for the installer
  (winget install JRSoftware.InnoSetup). Used by the release workflow on GitHub too.

  Usage:  powershell -ExecutionPolicy Bypass -File build\publish-windows.ps1 -Version 1.0.0
#>
param(
    [string] $Version = "1.0.0",
    [string] $Output = "artifacts"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$outputDir = Join-Path $root $Output
$publishDir = Join-Path $outputDir "windows"

if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $outputDir | Out-Null

Write-Host "Publishing YtMusicPlayer $Version for Windows..."
dotnet publish (Join-Path $root "src\YtMusicPlayer\YtMusicPlayer.csproj") `
    -f net10.0-windows10.0.19041.0 `
    -c Release `
    -p:RuntimeIdentifierOverride=win-x64 `
    -p:WindowsPackageType=None `
    -p:WindowsAppSDKSelfContained=true `
    -p:SelfContained=true `
    -p:PublishReadyToRun=true `
    -p:ApplicationDisplayVersion=$Version `
    -o $publishDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }

# The window icon MAUI generates, reused for Setup.exe.
$icon = Get-ChildItem -Path (Join-Path $root "src\YtMusicPlayer\obj\Release") -Recurse -Filter "appicon.ico" -ErrorAction SilentlyContinue |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
if ($icon -and -not (Test-Path (Join-Path $publishDir "appicon.ico"))) {
    Copy-Item $icon.FullName (Join-Path $publishDir "appicon.ico")
}

Write-Host "Packing the portable zip..."
$zip = Join-Path $outputDir "YtMusicPlayer-$Version-win-x64.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $publishDir "*") -DestinationPath $zip

Write-Host "Building the installer..."
$iscc = Get-Command "iscc.exe" -ErrorAction SilentlyContinue
$isccPath = if ($iscc) { $iscc.Source } else {
    @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe") |
        Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $isccPath) { throw "Inno Setup 6 was not found (winget install JRSoftware.InnoSetup)." }

& $isccPath "/DAppVersion=$Version" "/DSourceDir=$publishDir" "/DOutputDir=$outputDir" (Join-Path $root "installer\YtMusicPlayer.iss")
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed ($LASTEXITCODE)" }

Write-Host "Done:"
Get-ChildItem $outputDir -File | ForEach-Object { Write-Host "  $($_.Name)  $([math]::Round($_.Length / 1MB, 1)) MB" }
