@echo off
title InstaFleet Windows Setup
echo.
echo   InstaFleet v1.1.0 — Lightweight Windows Installer
echo   -------------------------------------------------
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
