@echo off
title InstaFleet v2.2.0 Windows Setup
echo.
echo   InstaFleet v2.2.0 — Easy Self-Contained Windows Setup
echo   -----------------------------------------------------
echo   No .NET install or administrator rights required.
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
