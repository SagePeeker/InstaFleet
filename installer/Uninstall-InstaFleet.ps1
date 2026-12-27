param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA "Programs\InstaFleet"),
    [switch]$RemoveUserData,
    [switch]$NoShortcuts,
    [switch]$NoRegistry,
    [switch]$Quiet
)

$ErrorActionPreference = "SilentlyContinue"
Get-Process -Name "InstaFleet" | Stop-Process -Force

if (-not $NoShortcuts) {
    Remove-Item (Join-Path ([Environment]::GetFolderPath("Desktop")) "InstaFleet.lnk") -Force
    Remove-Item (Join-Path ([Environment]::GetFolderPath("Programs")) "InstaFleet") -Recurse -Force
}

if (-not $NoRegistry) {
    Remove-Item "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\InstaFleet" -Recurse -Force
}

if (Test-Path $InstallDir) {
    Remove-Item $InstallDir -Recurse -Force
}

if ($RemoveUserData) {
    $dataDir = Join-Path $env:LOCALAPPDATA "InstaFleet"
    if (Test-Path $dataDir) { Remove-Item $dataDir -Recurse -Force }
}

if (-not $Quiet) {
    Write-Host "InstaFleet has been uninstalled cleanly." -ForegroundColor Green
    if (-not $RemoveUserData) {
        Write-Host "Note: Your encrypted account data remains in %LOCALAPPDATA%\InstaFleet (pass -RemoveUserData to delete it)."
    }
}
