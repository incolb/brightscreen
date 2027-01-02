# Changelog

All notable changes to **BrightScreen** are documented in this file.

## [1.0.1] - 2027-01-02

### Improved
- **100% Zero-Click Automatic Updates:**
  - Always-on background updater with GitHub API `ETag` (`304 Not Modified`, zero rate-limit cost) checking every 30 minutes, 8 seconds after boot (with 60s / 5m offline retries), automatically on network reconnect, and after waking from sleep.
  - Removed manual "Check Update" friction — updates download, verify SHA-256, apply silently in place, and relaunch automatically while preserving 100% of user settings and display calibrations.

## [1.0.0] - 2027-01-01

### Added
- **Universal Hybrid Display Engine** supporting any Windows 10/11 monitor configuration:
  - Laptop internal backlight via WMI (`WmiMonitorBrightnessMethods`).
  - External monitor hardware brightness & contrast via capability-verified DDC/CI (`dxva2.dll`) with non-blocking coalescing I2C writes.
  - Per-monitor continuous 16-bit GPU Gamma LUT (`0%` true blackout -> `100%` native -> `130%` MAX Overdrive Luminance Boost) with automatic GDI-safe clamp + click-through dimmer overlay fallback.
  - Windows HDR & DWM 5x5 color matrix pipeline (`Magnification.dll`) for saturation (`0–150%`), color filters (`Normal`, `Grayscale`, `Sepia`, `Invert`), and HDR compatibility.
  - Automatic recovery after monitor plug/unplug, sleep/wake, lock screen unlock, and a 3-second gamma LUT watchdog.
- **EDID Hardware Display Analyzer & `✦ Optimized` Preset:**
  - Reads real monitor EDID binary descriptors (diagonal size, native gamma, 10-bit CIE primaries, sRGB gamut coverage, white point Kelvin) and generates tailored per-monitor optimal presets.
- **Compact Drawer-First UI & 4 Live Themes:**
  - Always-ready **Brightness** & **Contrast** fluid VSync sliders, monitor switcher, `✦ Optimized` button, and emergency reset keycap tablo on the main panel; presets, color temperature (`1900K–10000K`), saturation, gamma, RGB channels, color filters, and day/night schedule tucked neatly inside an animated drawer.
  - **Default** and **Monochrome-Glass UI** styles in both **Dark** and **Light** modes with razor-sharp ClearType text, pixel-snapped borders, and zero-blur sibling window shadows.
- **Dual Selectable Crisp App Icons:**
  - Choose between **Warm Sun** and **Monochrome Glass** in Settings — pure GPU vector rendering inside the app (`44x44` header, `36x36` picker) and 4x supersampled multi-DPI `.ico` applied live to Taskbar, System Tray, Start Menu, and Windows Installed Apps.
- **Customizable Emergency Reset Hotkey:**
  - Record any custom global backup shortcut (default `Ctrl+Alt+R`) in Settings with instant conflict detection and live tablo updates.
- **Standalone Windows App Packaging & Seamless Auto-Updater:**
  - Native Inno Setup Windows installer (`BrightScreen-v1.0.0-win-x64-Setup.exe`) with Desktop shortcut, Start Menu group, `App Paths`, and Windows Settings Installed Apps registration, plus zero-install portable `.exe` and `.zip`.
  - Built-in GitHub Releases auto-updater (`https://github.com/incolb/brightscreen/releases`) with SHA-256 verification and silent in-place upgrades (no manual reinstall needed).
  - Double-redundant settings persistence (`%AppData%\BrightScreen\settings.json` + `.backup` mirror + pre-update snapshot) that preserves and restores all user preferences and display calibrations across updates.
