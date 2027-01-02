param(
    [string]$SourceExe = "",
    [string]$SourceIcon = "",
    [switch]$NoDesktopShortcut
)

$ErrorActionPreference = "Stop"

# Auto-detect either the Release ZIP layout (files next to install.ps1) or repository build layout
if ([string]::IsNullOrWhiteSpace($SourceExe)) {
    $candidates = @(
        (Join-Path $PSScriptRoot "BrightScreen.exe"),
        (Join-Path $PSScriptRoot "publish\BrightScreen.exe")
    )
    $SourceExe = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
}

if ([string]::IsNullOrWhiteSpace($SourceExe) -or -not (Test-Path $SourceExe)) {
    throw "BrightScreen.exe topilmadi. Avval release papkasidan ishga tushiring yoki 'dotnet publish' bajaring."
}

if ([string]::IsNullOrWhiteSpace($SourceIcon)) {
    $iconCandidates = @(
        (Join-Path $PSScriptRoot "BrightScreenWarm.ico"),
        (Join-Path $PSScriptRoot "BrightScreen.ico"),
        (Join-Path $PSScriptRoot "src\BrightScreen\Assets\BrightScreenWarm.ico")
    )
    $SourceIcon = $iconCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
}

$installDir = Join-Path $env:LOCALAPPDATA "Programs\BrightScreen"
$targetExe = Join-Path $installDir "BrightScreen.exe"
$targetIcon = Join-Path $installDir "BrightScreenWarm.ico"
$targetUninst = Join-Path $installDir "uninstall.ps1"

# Read the selected executable before modifying the existing installation.
$binaryVersion = (Get-Item -LiteralPath $SourceExe).VersionInfo
$displayVersion = '{0}.{1}.{2}' -f $binaryVersion.FileMajorPart, $binaryVersion.FileMinorPart, $binaryVersion.FileBuildPart

# Stop running BrightScreen cleanly before updating binary
Get-Process -Name "BrightScreen" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 350

New-Item -ItemType Directory -Force -Path $installDir | Out-Null
Copy-Item -Path $SourceExe -Destination $targetExe -Force

if (-not [string]::IsNullOrWhiteSpace($SourceIcon) -and (Test-Path $SourceIcon)) {
    $iconDir = Split-Path $SourceIcon
    foreach ($icoName in @("BrightScreen.ico", "BrightScreenWarm.ico", "BrightScreenMono.ico")) {
        $src = Join-Path $iconDir $icoName
        if (Test-Path $src) {
            Copy-Item -Path $src -Destination (Join-Path $installDir $icoName) -Force
        }
    }
}

# Honor the user's saved icon variant if settings.json already exists
$activeIcon = if (Test-Path $targetIcon) { $targetIcon } else { $targetExe }
$settingsJson = Join-Path $env:APPDATA "BrightScreen\settings.json"
if (Test-Path $settingsJson) {
    try {
        $parsed = Get-Content $settingsJson -Raw | ConvertFrom-Json
        if ($parsed.appIcon -eq "MonochromeGlass") {
            $monoPath = Join-Path $installDir "BrightScreenMono.ico"
            if (Test-Path $monoPath) { $activeIcon = $monoPath }
        }
    } catch { }
}

$localUninst = Join-Path $PSScriptRoot "uninstall.ps1"
if (Test-Path $localUninst) {
    Copy-Item -Path $localUninst -Destination $targetUninst -Force
}

$wsh = New-Object -ComObject WScript.Shell

# 1. Start Menu folder shortcut (clean standalone app group in Windows All Apps)
$startMenuRoot = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs"
$legacyStartShortcut = Join-Path $startMenuRoot "BrightScreen.lnk"
if (Test-Path $legacyStartShortcut) { Remove-Item $legacyStartShortcut -Force -ErrorAction SilentlyContinue }

$startMenuGroup = Join-Path $startMenuRoot "BrightScreen"
New-Item -ItemType Directory -Force -Path $startMenuGroup | Out-Null
$startShortcut = Join-Path $startMenuGroup "BrightScreen.lnk"
$sc = $wsh.CreateShortcut($startShortcut)
$sc.TargetPath = $targetExe
$sc.WorkingDirectory = $installDir
$sc.Description = "BrightScreen — Fast Windows Display Brightness, Contrast & Color Control"
$sc.IconLocation = "$activeIcon,0"
$sc.Save()

# 2. Desktop shortcut (Rabochiy stol yorlig'i)
$desktopShortcut = Join-Path ([Environment]::GetFolderPath("Desktop")) "BrightScreen.lnk"
if (-not $NoDesktopShortcut) {
    $dsc = $wsh.CreateShortcut($desktopShortcut)
    $dsc.TargetPath = $targetExe
    $dsc.WorkingDirectory = $installDir
    $dsc.Description = "BrightScreen — Fast Windows Display Brightness, Contrast & Color Control"
    $dsc.IconLocation = "$activeIcon,0"
    $dsc.Save()
}

# 3. Register in Windows Settings -> Apps -> Installed Apps & Control Panel -> Programs
$uninstKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\BrightScreen"
New-Item -Path $uninstKey -Force | Out-Null
$sizeKB = [int][Math]::Ceiling((Get-Item $targetExe).Length / 1KB)
$today = (Get-Date).ToString("yyyyMMdd")
$uninstCmd = "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$targetUninst`""

Set-ItemProperty -Path $uninstKey -Name "DisplayName" -Value "BrightScreen"
Set-ItemProperty -Path $uninstKey -Name "DisplayVersion" -Value $displayVersion
Set-ItemProperty -Path $uninstKey -Name "Publisher" -Value "BrightScreen"
Set-ItemProperty -Path $uninstKey -Name "InstallDate" -Value $today
Set-ItemProperty -Path $uninstKey -Name "InstallLocation" -Value "$installDir\"
Set-ItemProperty -Path $uninstKey -Name "DisplayIcon" -Value $activeIcon
Set-ItemProperty -Path $uninstKey -Name "EstimatedSize" -Value $sizeKB -Type DWord
Set-ItemProperty -Path $uninstKey -Name "MajorVersion" -Value $binaryVersion.FileMajorPart -Type DWord
Set-ItemProperty -Path $uninstKey -Name "MinorVersion" -Value $binaryVersion.FileMinorPart -Type DWord
Set-ItemProperty -Path $uninstKey -Name "VersionMajor" -Value $binaryVersion.FileMajorPart -Type DWord
Set-ItemProperty -Path $uninstKey -Name "VersionMinor" -Value $binaryVersion.FileMinorPart -Type DWord
Set-ItemProperty -Path $uninstKey -Name "NoModify" -Value 1 -Type DWord
Set-ItemProperty -Path $uninstKey -Name "NoRepair" -Value 1 -Type DWord
Set-ItemProperty -Path $uninstKey -Name "UninstallString" -Value $uninstCmd
Set-ItemProperty -Path $uninstKey -Name "QuietUninstallString" -Value $uninstCmd

# 4. Register Windows App Path (Win+R -> BrightScreen & Shell app recognition)
$appPathKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\App Paths\BrightScreen.exe"
New-Item -Path $appPathKey -Force | Out-Null
Set-ItemProperty -Path $appPathKey -Name "(Default)" -Value $targetExe
Set-ItemProperty -Path $appPathKey -Name "Path" -Value $installDir

# 5. Notify Windows Explorer immediately so Desktop & Start Menu refresh icons
Add-Type -Name ShellRefresh -Namespace BrightScreenInstall -MemberDefinition @'
[System.Runtime.InteropServices.DllImport("shell32.dll")]
public static extern void SHChangeNotify(uint wEventId, uint uFlags, System.IntPtr dwItem1, System.IntPtr dwItem2);
'@ -ErrorAction SilentlyContinue
try { [BrightScreenInstall.ShellRefresh]::SHChangeNotify(0x08000000, 0x0000, [IntPtr]::Zero, [IntPtr]::Zero) } catch { }

Write-Output "Installed BrightScreen v$displayVersion successfully:"
Write-Output "  Executable : $targetExe"
Write-Output "  Desktop    : $desktopShortcut"
Write-Output "  Start Menu : $startShortcut"
Write-Output "  Apps Entry : $uninstKey"
