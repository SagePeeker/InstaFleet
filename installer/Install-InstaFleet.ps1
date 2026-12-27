param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA "Programs\InstaFleet"),
    [switch]$NoShortcuts,
    [switch]$NoRegistry,
    [switch]$Quiet
)

$ErrorActionPreference = "Stop"
$Version = "1.1.0"
$AppName = "InstaFleet"
$ScriptRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$PayloadDir = Join-Path $ScriptRoot "app"

if (-not (Test-Path (Join-Path $PayloadDir "InstaFleet.exe"))) {
    throw "Installer payload missing: $(Join-Path $PayloadDir 'InstaFleet.exe')"
}

# Verify .NET 9 Desktop Runtime is present before copying files.
$dotnetCmd = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnetCmd) {
    Write-Warning ".NET 9 Desktop Runtime was not detected on PATH. Download from https://dotnet.microsoft.com/download/dotnet/9.0 if InstaFleet fails to launch."
} else {
    $runtimes = & dotnet --list-runtimes 2>$null
    if (-not ($runtimes -match "Microsoft\.WindowsDesktop\.App 9\.")) {
        Write-Warning "Microsoft.WindowsDesktop.App 9.x not found. Install the .NET 9 Desktop Runtime from https://dotnet.microsoft.com/download/dotnet/9.0."
    }
}

# Stop running InstaFleet cleanly before updating files.
Get-Process -Name "InstaFleet" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
Copy-Item -Path (Join-Path $PayloadDir "*") -Destination $InstallDir -Recurse -Force
Copy-Item -Path (Join-Path $ScriptRoot "Uninstall-InstaFleet.ps1") -Destination (Join-Path $InstallDir "Uninstall-InstaFleet.ps1") -Force

$exePath = Join-Path $InstallDir "InstaFleet.exe"
$uninstallCmd = "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$(Join-Path $InstallDir 'Uninstall-InstaFleet.ps1')`""

if (-not $NoShortcuts) {
    $wsh = New-Object -ComObject WScript.Shell
    $desktopLnk = Join-Path ([Environment]::GetFolderPath("Desktop")) "$AppName.lnk"
    $sc1 = $wsh.CreateShortcut($desktopLnk)
    $sc1.TargetPath = $exePath
    $sc1.WorkingDirectory = $InstallDir
    $sc1.IconLocation = "$exePath,0"
    $sc1.Description = "InstaFleet — Multi-Account Instagram Manager"
    $sc1.Save()

    $startMenuDir = Join-Path ([Environment]::GetFolderPath("Programs")) $AppName
    New-Item -ItemType Directory -Force -Path $startMenuDir | Out-Null
    $startLnk = Join-Path $startMenuDir "$AppName.lnk"
    $sc2 = $wsh.CreateShortcut($startLnk)
    $sc2.TargetPath = $exePath
    $sc2.WorkingDirectory = $InstallDir
    $sc2.IconLocation = "$exePath,0"
    $sc2.Description = "InstaFleet — Multi-Account Instagram Manager"
    $sc2.Save()
}

if (-not $NoRegistry) {
    $regPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\InstaFleet"
    New-Item -Path $regPath -Force | Out-Null
    Set-ItemProperty -Path $regPath -Name "DisplayName" -Value $AppName
    Set-ItemProperty -Path $regPath -Name "DisplayVersion" -Value $Version
    Set-ItemProperty -Path $regPath -Name "Publisher" -Value "InstaFleet Local Build"
    Set-ItemProperty -Path $regPath -Name "InstallLocation" -Value $InstallDir
    Set-ItemProperty -Path $regPath -Name "DisplayIcon" -Value "$exePath,0"
    Set-ItemProperty -Path $regPath -Name "UninstallString" -Value $uninstallCmd
    Set-ItemProperty -Path $regPath -Name "NoModify" -Value 1 -Type DWord
    Set-ItemProperty -Path $regPath -Name "NoRepair" -Value 1 -Type DWord
    $sizeKb = [int][math]::Ceiling((Get-ChildItem $InstallDir -Recurse -File | Measure-Object Length -Sum).Sum / 1KB)
    Set-ItemProperty -Path $regPath -Name "EstimatedSize" -Value $sizeKb -Type DWord
}

if (-not $Quiet) {
    Write-Host "Installed $AppName v$Version to:" -ForegroundColor Green
    Write-Host "  $InstallDir"
    if (-not $NoShortcuts) { Write-Host "Shortcuts created on Desktop and Start Menu." }
    if (-not $NoRegistry) { Write-Host "Registered in Windows Installed Apps (per-user, no admin required)." }
    Write-Host ""
    Write-Host "Optional (for video overlays): winget install Gyan.FFmpeg" -ForegroundColor Cyan
}
