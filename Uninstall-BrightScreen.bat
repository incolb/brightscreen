@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0uninstall.ps1"
echo.
echo BrightScreen has been removed.
timeout /t 2 >nul
