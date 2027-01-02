# Changelog

All notable changes to **BrightScreen** are documented in this file.

## Unreleased

- Tagged builds derive the Windows application version from the release tag. The ZIP installer reads the executable version for Windows Installed Apps.
- Automatic updates require a matching package and a single valid checksum entry. Incomplete releases are checked again later.
- Added update regression tests, a multilingual offline display report, a manual test guide and GitHub report templates.

## [0.0.0] - 2027-01-02

### Final Release
- **Universal Hybrid Display Engine** supporting any Windows 10/11 monitor configuration:
  - Laptop internal backlight via WMI (`WmiMonitorBrightnessMethods`).
  - External monitor hardware brightness & contrast via capability-verified DDC/CI (`dxva2.dll`) with non-blocking coalescing I2C writes.
  - Per-monitor continuous 16-bit GPU Gamma LUT (`0%` true blackout -> `100%` native -> `130%` MAX Overdrive Luminance Boost) with automatic GDI-safe clamp + click-through dimmer overlay fallback.
  - Windows HDR & DWM 5x5 color matrix pipeline (`Magnification.dll`) for saturation (`0–150%`), color filters (`Normal`, `Grayscale`, `Sepia`, `Invert`), and HDR compatibility.
  - Automatic recovery after monitor plug/unplug, sleep/wake, lock screen unlock, and a 3-second gamma LUT watchdog.
- **EDID Hardware Display Analyzer & `✦ Optimized` Preset:**
  - Reads real monitor EDID binary descriptors (diagonal size, native gamma, 10-bit CIE primaries, sRGB gamut coverage, white point Kelvin) and generates tailored per-monitor optimal presets.
- **Compact Drawer-First UI & 4 Crisp Glass Themes:**
  - Always-ready **Brightness** & **Contrast** fluid VSync sliders, monitor switcher, `✦ Optimized` button, and emergency reset keycap tablo on the main panel; presets, color temperature (`1900K–10000K`), saturation, gamma, RGB channels, color filters, and day/night schedule tucked neatly inside an animated drawer.
  - **Default** and **Monochrome-Glass UI** styles in both **Dark** and **Light** modes with razor-sharp ClearType text, pixel-snapped borders, and dedicated sibling window shadows.
- **Dual Selectable Crisp App Icons:**
  - Choose between **Warm Sun** and **Monochrome Glass** in Settings — pure GPU vector rendering inside the app (`44x44` header, `36x36` picker) and 4x supersampled multi-DPI `.ico` synced live across Taskbar, System Tray, Desktop, Start Menu, and Windows Installed Apps.
- **Customizable Emergency Reset Hotkey:**
  - Record any custom global backup shortcut (default `Ctrl+Alt+R`) in Settings with instant conflict detection and live tablo updates.
- **100% Zero-Click Automatic Updates & Settings Preservation:**
  - Always-on background updater backed by `https://github.com/incolb/brightscreen/releases` with `ETag` (`304 Not Modified`, zero rate-limit cost), SHA-256 verification, silent in-place upgrades (zero manual reinstall), and double-redundant settings storage (`%AppData%\BrightScreen\settings.json` + `.backup` mirror + pre-update snapshot).
- **Standalone Windows App Packaging:**
  - Native Inno Setup installer (`BrightScreen-v0.0.0-win-x64-Setup.exe`), portable single-file `.exe`, script `.zip`, and `UZ / EN / RU` live localization.
