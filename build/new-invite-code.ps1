<#
  Makes a new invite code for signing in through your Google project, and prints it.
  Afterwards commit and push invite/google-client.enc (Git Changes in Visual Studio):
  then the new code works and the old one no longer does. Devices that already entered a code
  keep working; to cut them off too, create a new OAuth client in Google Cloud first, save its
  files as src/YtMusicPlayer/google-client*.local.json, then run this.

  Usage:  powershell -ExecutionPolicy Bypass -File build\new-invite-code.ps1
#>
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
dotnet run --project (Join-Path $root "tools\YtMusicPlayer.InviteTool") -c Release -- $root
if ($LASTEXITCODE -ne 0) { throw "Making the invite failed ($LASTEXITCODE)" }
