@echo off
title InstaFleet v2.3.0 Windows Setup
echo.
echo   InstaFleet v2.3.0 — Upgrade-Safe Self-Contained Windows Setup
echo   -------------------------------------------------------------
echo   Existing connected accounts are automatically backed up and kept!
echo.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-InstaFleet.ps1"
if errorlevel 1 (
    echo.
    echo [ERROR] Installation failed. See message above.
    pause
    exit /b 1
)
echo.
pause
