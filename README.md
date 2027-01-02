# BrightScreen

Control brightness, contrast and color on Windows 10 and 11 x64. Switch between the laptop panel and an external display from the system tray. The interface supports English, O‘zbekcha and Русский.

[Download for Windows](https://github.com/incolb/brightscreen/releases/latest) · [Display check](docs/display-testing.md) · [Report a problem](https://github.com/incolb/brightscreen/issues/new/choose) · [Build history](https://github.com/incolb/brightscreen/actions/workflows/release.yml)

**O‘zbekcha** — [Releases](https://github.com/incolb/brightscreen/releases/latest) sahifasida **Assets** bo‘limini oching. O‘rnatish uchun `Setup.exe`, o‘rnatmasdan ishlatish uchun `portable.exe` bilan tugaydigan faylni tanlang. [O‘zbekcha sinov](docs/display-testing.md#ozbekcha).

**Русский** — В разделе **Assets** на [странице выпуска](https://github.com/incolb/brightscreen/releases/latest) выберите файл с окончанием `Setup.exe` для установки или `portable.exe` для запуска без установки. [Проверка экрана](docs/display-testing.md#russian).

## Choose a package

| File suffix in the latest release | Use it for |
| --- | --- |
| `-win-x64-Setup.exe` | Per-user installation with Start menu shortcuts and an uninstaller in Windows Settings. |
| `-win-x64-portable.exe` | Running the app from a writable folder. Settings are kept in `%AppData%\BrightScreen`. |
| `-win-x64.zip` | Script installation. Extract the archive before running `Install-BrightScreen.bat`. |
| `SHA256SUMS.txt` | Compare the entry for your exact package with the result of `Get-FileHash` in PowerShell. |

The Windows packages include the runtime. GitHub’s **Source code** archives are for building the project. See the [changelog](CHANGELOG.md) for differences between the latest download and work on the main branch.

## First use

1. Open the panel from the tray. Check the emergency reset shortcut in Settings before adjusting brightness. Its default is **Ctrl + Alt + R** and it resets all displays.
2. Select a display. Note its original settings, then try a small brightness change. With multiple displays, check which screens changed.
3. Use a preset such as Night, Reading or Design, or adjust color temperature, gamma and individual RGB channels. Save your preferred settings as a custom preset.

| Shortcut | Action |
| --- | --- |
| Ctrl + Alt + B | Toggle the control panel |
| Ctrl + Alt + ↑ / ↓ | Raise or lower brightness |
| Ctrl + Alt + → / ← | Raise or lower contrast |
| Ctrl + Alt + N | Toggle night mode |
| Right-click a slider | Reset that control |

## Display support

| Setup | What to check |
| --- | --- |
| Laptop panel | Windows may expose backlight control through WMI. Compare the setting with Windows brightness controls. |
| HDMI or DisplayPort monitor | Hardware adjustments depend on DDC/CI support. Check the monitor menu and whether a dock or adapter is in use. |
| No hardware controls | A gamma adjustment or dimming overlay can change the visible image while the physical backlight stays at the same level. |
| HDR or several monitors | Some color effects can affect more than one display. Check each screen separately after switching HDR or waking the PC. |

A setting above 100% changes the image processing. It cannot raise a display’s physical peak brightness beyond its hardware limits. For color-critical work, use a measured calibration and check whether any software filters are active.

## Help test a display

Use the [five-minute checklist](docs/display-testing.md) or [download the offline report form](https://github.com/incolb/brightscreen/raw/refs/heads/main/docs/display-check.html). Save the HTML file and open it in your browser. It works in three languages, stores no results on a server and lets you save a Markdown report. Share only what you are comfortable publishing.

[Search issues](https://github.com/incolb/brightscreen/issues) before filing a new one. Include the release, package type, Windows build, display connection, steps and actual result. Please omit serial numbers, raw EDID, full logs and personal files.

## Build from source

On Windows x64, install the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). From the repository root, run these commands in PowerShell.

```powershell
dotnet build BrightScreen.sln -c Release
dotnet test BrightScreen.sln -c Release --no-build
dotnet run --project src/BrightScreen/BrightScreen.csproj -c Release --no-build
```

To create a standalone executable, use the same publish settings as the Windows workflow.

```powershell
dotnet publish src/BrightScreen/BrightScreen.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publish
```

- [BrightScreen.Core](src/BrightScreen.Core) contains display routing, color calculations, presets, settings and update metadata handling.
- [BrightScreen](src/BrightScreen) contains the WPF interface, tray controls, hotkeys and update service.
- [Tests](tests/BrightScreen.Tests) cover calculations, settings, scheduling, routing and update selection.
- [Contributing](CONTRIBUTING.md) describes how to report results, submit changes and verify packages.

## License

[MIT](LICENSE)
