$ErrorActionPreference = "SilentlyContinue"

Get-Process -Name "BrightScreen" | Stop-Process -Force
Start-Sleep -Milliseconds 350

$desktopShortcut = Join-Path ([Environment]::GetFolderPath("Desktop")) "BrightScreen.lnk"
if (Test-Path $desktopShortcut) { Remove-Item $desktopShortcut -Force }

$startMenuGroup = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\BrightScreen"
if (Test-Path $startMenuGroup) { Remove-Item $startMenuGroup -Recurse -Force }

$legacyStartShortcut = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\BrightScreen.lnk"
if (Test-Path $legacyStartShortcut) { Remove-Item $legacyStartShortcut -Force }

Remove-Item -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\BrightScreen" -Recurse -Force
Remove-Item -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\App Paths\BrightScreen.exe" -Recurse -Force
Remove-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "BrightScreen" -Force

$installDir = Join-Path $env:LOCALAPPDATA "Programs\BrightScreen"
if (Test-Path $installDir) {
    Remove-Item -Path $installDir -Recurse -Force
}

Write-Output "BrightScreen uninstalled cleanly."
