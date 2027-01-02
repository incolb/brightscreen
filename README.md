# BrightScreen

**Fast, fluid, ultra-crisp display brightness, contrast, and color control for Windows 10 & Windows 11.**

> *O'zbekcha:* **BrightScreen** — Windows 10/11 kompyuterlari va istalgan monitor (noutbuk ekrani, tashqi HDMI/DP/DVI monitor, HDR yoki ko'p monitorli tizim) uchun yorug'lik, kontrast va rang haroratini o'ta silliq va tezkor boshqarish ilovasi.

---

## Highlights

- **Full-Range Brightness (`0%` Blackout → `100%` Native → `130%` MAX Boost):** Dim down to pitch-black (`0%`) at night or boost beyond native headroom (`101–130%`) when needed.
- **Universal Windows & Monitor Compatibility:**
  - **Laptop Backlight (WMI):** Native internal panel brightness control.
  - **External Monitors (DDC/CI):** Capability-verified hardware brightness & contrast via `dxva2.dll` with non-blocking async I2C queueing.
  - **Per-Monitor 16-bit GPU LUT + Overlay Fallback:** Works even on DVI/VGA/HDMI displays without DDC/CI, and seamlessly handles Windows GDI clamping via click-through per-monitor overlays.
  - **Windows HDR & Color Effects:** Detects active HDR displays via `QueryDisplayConfig` and pairs with DWM `Magnification.dll` 5×5 color matrices.
  - **Resilient Watchdog & Resume Sync:** Automatically restores active display calibration after monitor hot-plug, sleep/wake, UAC prompts, or lock screen unlock.
- **Hardware EDID Analysis (`✦ Optimized`):** Reads each monitor's real binary EDID data (panel size, native gamma, sRGB gamut coverage, white point) to recommend and apply a tailored `Optimized` profile per screen.
- **Compact Main Panel + Expandable Drawer:**
  - Main view keeps **Brightness**, **Contrast**, **Monitor Switcher**, **`✦ Optimized`**, and the **Emergency Reset Keycap Tablo** immediately ready.
  - Presets (`Standard`, `Night`, `Reading`, `Cinema`, `Gaming`, `Design`, plus custom presets), **Color Temperature (`1900K–10000K`)**, **Saturation (`0–150%`)**, **Gamma**, **RGB Gains**, **Color Filters** (`Normal`, `Grayscale`, `Sepia`, `Invert`), and **Auto Day/Night Schedule** open smoothly from the expandable drawer.
- **VSync Fluid Sliders & Crisp Glass UI:**
  - Custom `FluidSlider` animated at monitor refresh rate (`CompositionTarget.Rendering`), supporting drag, mouse wheel, and right-click reset.
  - **4 Live Themes:** `Default` & `Monochrome-Glass UI` in both **Dark** and **Light** modes with razor-sharp ClearType typography and pixel-snapped borders.
- **2 Selectable App Icons:** Switch live in Settings between **Warm Sun** and **Monochrome Glass** across the in-app vector emblem, Taskbar, System Tray, Start Menu, Desktop, and Windows Installed Apps.
- **Customizable Backup Emergency Reset Hotkey:** Change the global reset shortcut (default `Ctrl+Alt+R`) in Settings to any combination you prefer — even if brightness is lowered to `0%`, pressing your backup hotkey instantly restores all screens.
- **Seamless Automatic Updates (Zero Reinstall):** Checks [GitHub Releases](https://github.com/incolb/brightscreen/releases) automatically, verifies SHA-256 checksums, upgrades in place without requiring manual reinstallation, and preserves 100% of user settings & display calibrations in `%AppData%\BrightScreen\settings.json` (with automatic backup mirror recovery).
- **Multi-Language:** Live switching between **O'zbekcha (`UZ`)**, **English (`EN`)**, and **Русский (`RU`)**.

---

## Download & Installation (End Users)

No `.NET` runtime installation is required — release binaries are **self-contained (`win-x64`)** and work out of the box on any Windows 10 (1809+) or Windows 11 PC.

### Option 1: Windows Installer (`Setup.exe` — Recommended)
1. Download the latest **`BrightScreen-v*-win-x64-Setup.exe`** from [GitHub Releases](https://github.com/incolb/brightscreen/releases/latest).
2. Run the installer — no administrator privileges needed. It installs cleanly to `%LocalAppData%\Programs\BrightScreen`, creates **Desktop** and **Start Menu** shortcuts, and registers BrightScreen in **Windows Settings → Apps → Installed Apps** with a native uninstaller.
3. All future updates download, verify SHA-256, and install **100% automatically in the background** — no clicking "Check Update", no manual reinstall needed, and all user settings are preserved.

### Option 2: Portable Single-File Executable
1. Download the latest `BrightScreen-v*-win-x64-portable.exe` from [GitHub Releases](https://github.com/incolb/brightscreen/releases/latest).
2. Double-click to run immediately (also auto-updates 100% automatically in place!).

### Option 3: Script Installer Archive (`.zip`)
1. Download and extract the latest `BrightScreen-v*-win-x64.zip` from [GitHub Releases](https://github.com/incolb/brightscreen/releases/latest).
2. Double-click **`Install-BrightScreen.bat`** (or run `powershell -ExecutionPolicy Bypass -File .\install.ps1`).
3. To uninstall cleanly at any time, uninstall from Windows Settings or double-click **`Uninstall-BrightScreen.bat`**.

---

## Global Keyboard Shortcuts

| Shortcut | Action |
|---|---|
| `Ctrl + Alt + ↑` / `↓` | Brightness Up / Down |
| `Ctrl + Alt + →` / `←` | Contrast Up / Down |
| `Ctrl + Alt + N` | Toggle Quick Night Mode |
| `Ctrl + Alt + R` *(Customizable in Settings)* | **Emergency Instant Reset** (restores all monitors) |
| `Ctrl + Alt + B` | Toggle BrightScreen Panel |
| `Right-click` on any slider | Smoothly reset that parameter to default |

---

## Building From Source

### Prerequisites
- Windows 10 / 11 (x64)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

### Build & Run Tests
```powershell
dotnet build BrightScreen.sln -c Release
dotnet test BrightScreen.sln -c Release --no-build
```

### Publish Universal Self-Contained Single-File `.exe`
```powershell
dotnet publish src\BrightScreen\BrightScreen.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publish
```

---

## Architecture

```text
BrightScreen.sln
├── src/BrightScreen.Core/       # Pure display math, EDID analyzer, WMI, DDC/CI, GPU LUT, DWM Matrix, presets, settings, localization
├── src/BrightScreen/            # Native WPF UI, FluidSlider, BrandIcon vector control, 4 glass themes, hotkeys, tray, schedule, OSD
├── tests/BrightScreen.Tests/    # xUnit test suite covering gamma/matrix math, EDID analysis, hotkeys, schedule, and settings persistence
├── installer/BrightScreen.iss   # Official Inno Setup 6 Windows Installer script (Desktop + Start Menu + Installed Apps)
├── install.ps1 / uninstall.ps1  # Zero-admin PowerShell installer & uninstaller
└── .github/workflows/           # Automated CI build, test, and GitHub Release packaging
```

---

## License

Released under the [MIT License](LICENSE).
