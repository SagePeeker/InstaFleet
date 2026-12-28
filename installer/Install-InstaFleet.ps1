param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA "Programs\InstaFleet"),
    [switch]$NoShortcuts,
    [switch]$NoRegistry,
    [switch]$SkipFfmpegPrompt,
    [switch]$Quiet
)

$ErrorActionPreference = "Stop"
$Version = "2.3.0"
$AppName = "InstaFleet"
$ScriptRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$PayloadDir = Join-Path $ScriptRoot "app"

if (-not (Test-Path (Join-Path $PayloadDir "InstaFleet.exe"))) {
    throw "Installer payload missing: $(Join-Path $PayloadDir 'InstaFleet.exe')"
}

# Stop running InstaFleet cleanly before updating binaries.
Get-Process -Name "InstaFleet" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300

# UPGRADE SAFETY: Automatically back up existing user data (%LOCALAPPDATA%\InstaFleet\state.json)
# before installing/upgrading the application binary. Never overwrite or delete user accounts!
$DataDir = Join-Path $env:LOCALAPPDATA "InstaFleet"
$StateFile = Join-Path $DataDir "state.json"
$BackupNote = ""
if (Test-Path $StateFile) {
    $BackupsDir = Join-Path $DataDir "backups"
    New-Item -ItemType Directory -Force -Path $BackupsDir | Out-Null
    $Stamp = (Get-Date).ToUniversalTime().ToString("yyyyMMdd_HHmmss")
    $BakFile = Join-Path $BackupsDir "state_pre_install_v${Version}_$Stamp.json"
    Copy-Item -Path $StateFile -Destination $BakFile -Force
    try {
        $oldState = Get-Content $StateFile -Raw -Encoding UTF8 | ConvertFrom-Json
        $accCount = @($oldState.accounts).Count
        if ($accCount -eq 0 -and $null -ne $oldState.Accounts) { $accCount = @($oldState.Accounts).Count }
        $BackupNote = "Preserved $accCount existing connected account(s) (backup: $(Split-Path $BakFile -Leaf))."
    } catch {
        $BackupNote = "Backed up existing state.json to $(Split-Path $BakFile -Leaf)."
    }
    # Keep newest 10 snapshots
    Get-ChildItem $BackupsDir -Filter "state_*.json" | Sort-Object LastWriteTimeUtc -Descending | Select-Object -Skip 10 | Remove-Item -Force -ErrorAction SilentlyContinue
}

New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
Copy-Item -Path (Join-Path $PayloadDir "*") -Destination $InstallDir -Recurse -Force
Copy-Item -Path (Join-Path $ScriptRoot "Uninstall-InstaFleet.ps1") -Destination (Join-Path $InstallDir "Uninstall-InstaFleet.ps1") -Force

$guideSrc = Join-Path $ScriptRoot "SETUP_GUIDE.md"
if (Test-Path $guideSrc) {
    Copy-Item -Path $guideSrc -Destination (Join-Path $InstallDir "SETUP_GUIDE.md") -Force
}

$exePath = Join-Path $InstallDir "InstaFleet.exe"
$uninstallCmd = "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$(Join-Path $InstallDir 'Uninstall-InstaFleet.ps1')`""

if (-not $NoShortcuts) {
    $wsh = New-Object -ComObject WScript.Shell
    $desktopLnk = Join-Path ([Environment]::GetFolderPath("Desktop")) "$AppName.lnk"
    $sc1 = $wsh.CreateShortcut($desktopLnk)
    $sc1.TargetPath = $exePath
    $sc1.WorkingDirectory = $InstallDir
    $sc1.IconLocation = "$exePath,0"
    $sc1.Description = "InstaFleet v$Version — Multi-Account Instagram Manager"
    $sc1.Save()

    $startMenuDir = Join-Path ([Environment]::GetFolderPath("Programs")) $AppName
    New-Item -ItemType Directory -Force -Path $startMenuDir | Out-Null
    $startLnk = Join-Path $startMenuDir "$AppName.lnk"
    $sc2 = $wsh.CreateShortcut($startLnk)
    $sc2.TargetPath = $exePath
    $sc2.WorkingDirectory = $InstallDir
    $sc2.IconLocation = "$exePath,0"
    $sc2.Description = "InstaFleet v$Version — Multi-Account Instagram Manager"
    $sc2.Save()
}

if (-not $NoRegistry) {
    $regPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\InstaFleet"
    New-Item -Path $regPath -Force | Out-Null
    Set-ItemProperty -Path $regPath -Name "DisplayName" -Value $AppName
    Set-ItemProperty -Path $regPath -Name "DisplayVersion" -Value $Version
    Set-ItemProperty -Path $regPath -Name "Publisher" -Value "InstaFleet (Open Source MIT)"
    Set-ItemProperty -Path $regPath -Name "InstallLocation" -Value $InstallDir
    Set-ItemProperty -Path $regPath -Name "DisplayIcon" -Value "$exePath,0"
    Set-ItemProperty -Path $regPath -Name "UninstallString" -Value $uninstallCmd
    Set-ItemProperty -Path $regPath -Name "NoModify" -Value 1 -Type DWord
    Set-ItemProperty -Path $regPath -Name "NoRepair" -Value 1 -Type DWord
    $sizeKb = [int][math]::Ceiling((Get-ChildItem $InstallDir -Recurse -File | Measure-Object Length -Sum).Sum / 1KB)
    Set-ItemProperty -Path $regPath -Name "EstimatedSize" -Value $sizeKb -Type DWord
}

if (-not $Quiet) {
    Write-Host ""
    Write-Host "Installed $AppName v$Version (self-contained, no .NET runtime needed) to:" -ForegroundColor Green
    Write-Host "  $InstallDir"
    if ($BackupNote) { Write-Host "  $BackupNote" -ForegroundColor Cyan }
    if (-not $NoShortcuts) { Write-Host "Shortcuts created on Desktop and Start Menu." }
    if (-not $NoRegistry) { Write-Host "Registered in Windows Installed Apps (per-user, no admin required)." }
    Write-Host "Android APK (if bundled): $(Join-Path $ScriptRoot 'android\InstaFleet.apk')"
    Write-Host ""

    $ffmpegFound = Get-Command ffmpeg -ErrorAction SilentlyContinue
    if ($ffmpegFound) {
        Write-Host "FFmpeg detected: $($ffmpegFound.Source) (video overlays ready!)" -ForegroundColor Green
    } elseif (-not $SkipFfmpegPrompt) {
        $winget = Get-Command winget -ErrorAction SilentlyContinue
        if ($winget) {
            $ans = Read-Host "Install FFmpeg now via winget for video overlays/Reels frames? (Y/N)"
            if ($ans -match '^[Yy]') {
                & winget install --id Gyan.FFmpeg -e --accept-package-agreements --accept-source-agreements
            }
        } else {
            Write-Host "Optional (for video overlays): install FFmpeg or click '1-Click Install FFmpeg' inside InstaFleet." -ForegroundColor Cyan
        }
    }

    Write-Host ""
    Write-Host "Tip: Launch InstaFleet from your Desktop — your accounts & settings are kept intact!" -ForegroundColor Cyan
}
