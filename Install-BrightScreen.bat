@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1"
if errorlevel 1 (
    echo.
    echo Installation failed. Please review the message above.
    pause
    exit /b 1
)
echo.
echo BrightScreen installed! You can now launch it from the Windows Start Menu.
timeout /t 3 >nul
