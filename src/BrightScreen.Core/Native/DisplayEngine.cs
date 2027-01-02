using BrightScreen.Core.Math;
using BrightScreen.Core.Models;
using BrightScreen.Core.Services;

namespace BrightScreen.Core.Native;

/// <summary>
/// Thread-safe hybrid multi-monitor display controller coordinating WMI (laptop backlight),
/// DDC/CI (external monitor hardware brightness &amp; contrast), per-monitor continuous full-range
/// GDI GPU Gamma LUT (0% pitch black -> 100% native -> 130% MAX Boost), HDR-aware DWM
/// Magnification 5x5 color matrix, and per-monitor deep-dim overlay fallback.
/// </summary>
public sealed class DisplayEngine : IDisposable
{
    private readonly object _stateLock = new();
    private readonly WmiBrightnessBackend _wmi = new();
    private readonly DdcCiBackend _ddc = new();
    private readonly GammaRampBackend _gamma = new();
    private readonly MagnificationBackend _magnification = new();

    private readonly List<MonitorInfo> _monitors = new();
    private readonly Dictionary<string, MonitorAdjustment> _adjustments = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, bool> _gammaFallbackFlags = new(StringComparer.OrdinalIgnoreCase);

    private double _globalSaturation = 100.0;
    private ColorFilterMode _globalFilterMode = ColorFilterMode.Normal;
    private bool _disposed;

    public IReadOnlyList<MonitorInfo> Monitors
    {
        get
        {
            lock (_stateLock)
            {
                return _monitors.ToList();
            }
        }
    }

    public bool RestoreSoftwareOnDispose { get; set; } = true;

    public event Action<MonitorInfo, double>? DimmerOverlayChanged;
    public event Action<IReadOnlyCollection<string>>? ActiveMonitorsUpdated;

    public IReadOnlyList<MonitorInfo> RefreshMonitors(
        ControlMode globalMode = ControlMode.Auto,
        IReadOnlyDictionary<string, MonitorControlOverride>? monitorOverrides = null,
        bool probeHardwareSynchronously = true)
    {
        var metadata = Win32DisplayApi.QueryActiveDisplayMetadata();
        var discovered = new List<(IntPtr HMonitor, Win32DisplayApi.MONITORINFOEX Info)>();

        Win32DisplayApi.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMon, IntPtr _, ref Win32DisplayApi.RECT _, IntPtr _) =>
        {
            var mi = new Win32DisplayApi.MONITORINFOEX { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Win32DisplayApi.MONITORINFOEX>() };
            if (Win32DisplayApi.GetMonitorInfo(hMon, ref mi))
            {
                discovered.Add((hMon, mi));
            }
            return true;
        }, IntPtr.Zero);

        discovered.Sort((a, b) =>
        {
            bool aPrim = (a.Info.dwFlags & Win32DisplayApi.MONITORINFOF_PRIMARY) != 0;
            bool bPrim = (b.Info.dwFlags & Win32DisplayApi.MONITORINFOF_PRIMARY) != 0;
            if (aPrim != bPrim) return aPrim ? -1 : 1;
            int leftCmp = a.Info.rcMonitor.Left.CompareTo(b.Info.rcMonitor.Left);
            return leftCmp != 0 ? leftCmp : a.Info.rcMonitor.Top.CompareTo(b.Info.rcMonitor.Top);
        });

        var built = new List<MonitorInfo>(discovered.Count);
        int index = 1;
        foreach (var (hMon, mi) in discovered)
        {
            string deviceName = mi.szDevice?.Trim() ?? $"DISPLAY{index}";
            bool isPrimary = (mi.dwFlags & Win32DisplayApi.MONITORINFOF_PRIMARY) != 0;
            int width = mi.rcMonitor.Right - mi.rcMonitor.Left;
            int height = mi.rcMonitor.Bottom - mi.rcMonitor.Top;

            metadata.TryGetValue(deviceName, out var meta);
            bool isInternal = meta?.IsInternal ?? false;
            bool isHdr = meta?.IsHdrActive ?? false;

            string stableId = !string.IsNullOrWhiteSpace(meta?.DevicePath)
                ? meta.DevicePath
                : deviceName;

            var info = new MonitorInfo
            {
                Id = stableId,
                DeviceName = deviceName,
                Index = index,
                IsPrimary = isPrimary,
                IsInternal = isInternal,
                IsHdrActive = isHdr,
                OutputTechnology = meta?.OutputTechnology ?? 0,
                Left = mi.rcMonitor.Left,
                Top = mi.rcMonitor.Top,
                Width = width,
                Height = height,
                HMonitor = hMon
            };

            info.SupportsGammaRamp = _gamma.CaptureInitialRamp(deviceName);

            string edidName = meta?.FriendlyName ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(edidName))
            {
                info.FriendlyName = edidName;
            }
            else if (info.IsInternal)
            {
                info.FriendlyName = "Ichki ekran";
            }
            else
            {
                info.FriendlyName = $"Monitor {index}";
            }

            info.Analysis = DisplayAnalyzer.AnalyzeMonitor(info);
            built.Add(info);
            index++;
        }

        lock (_stateLock)
        {
            _ddc.Clear();
            _monitors.Clear();
            _monitors.AddRange(built);

            var activeIds = new HashSet<string>(built.Select(m => m.Id), StringComparer.OrdinalIgnoreCase);
            foreach (var staleKey in _gammaFallbackFlags.Keys.Where(k => !activeIds.Contains(k)).ToList())
            {
                _gammaFallbackFlags.Remove(staleKey);
            }

            foreach (var info in built)
            {
                if (!_adjustments.ContainsKey(info.Id))
                {
                    var neutral = MonitorAdjustment.CreateNeutral(MonitorAdjustment.NaturalBrightness, 50.0);
                    neutral.Saturation = _globalSaturation;
                    neutral.FilterMode = _globalFilterMode;
                    _adjustments[info.Id] = neutral;
                }
            }
        }

        _gamma.PruneDisconnected(built.Select(m => m.DeviceName));
        ActiveMonitorsUpdated?.Invoke(built.Select(m => m.Id).ToList());

        AppLogger.Info("DisplayEngine", $"Discovered {built.Count} display(s): " +
            string.Join("; ", built.Select(m => $"{m.FriendlyName}({m.DeviceName} {m.ResolutionText} HDR={m.IsHdrActive} Gamma={m.SupportsGammaRamp})")));

        if (probeHardwareSynchronously)
        {
            ProbeHardwareForCurrentMonitors(globalMode, monitorOverrides);
        }

        return built;
    }

    public void ProbeHardwareForCurrentMonitors(
        ControlMode globalMode = ControlMode.Auto,
        IReadOnlyDictionary<string, MonitorControlOverride>? monitorOverrides = null)
    {
        if (_disposed) return;

        List<MonitorInfo> snapshot;
        lock (_stateLock)
        {
            snapshot = _monitors.ToList();
        }

        var wmiDisplays = _wmi.QueryDisplays();
        bool wmiAssigned = false;

        foreach (var info in snapshot)
        {
            if (_disposed) return;

            if ((info.IsInternal || (wmiDisplays.Count > 0 && info.IsPrimary)) && !wmiAssigned && wmiDisplays.Count > 0)
            {
                info.SupportsWmiBrightness = true;
                info.WmiInstanceName = wmiDisplays[0].InstanceName;
                info.InitialHardwareBrightness = wmiDisplays[0].CurrentBrightness;
                wmiAssigned = true;
            }
            else
            {
                var ddc = _ddc.ProbeAndRegister(info.Id, info.HMonitor);
                if (ddc is not null)
                {
                    if (ddc.SupportsBrightness)
                    {
                        info.SupportsDdcBrightness = true;
                        info.DdcBrightnessVerified = ddc.BrightnessVerified;
                        info.DdcBrightnessMin = ddc.BrightnessMin;
                        info.DdcBrightnessMax = ddc.BrightnessMax;
                        info.InitialHardwareBrightness = DdcCiBackend.NormalizeToPercent(
                            ddc.BrightnessCurrent, ddc.BrightnessMin, ddc.BrightnessMax);
                    }
                    if (ddc.SupportsContrast)
                    {
                        info.SupportsDdcContrast = true;
                        info.DdcContrastVerified = ddc.ContrastVerified;
                        info.DdcContrastMin = ddc.ContrastMin;
                        info.DdcContrastMax = ddc.ContrastMax;
                        info.InitialHardwareContrast = DdcCiBackend.NormalizeToPercent(
                            ddc.ContrastCurrent, ddc.ContrastMin, ddc.ContrastMax);
                    }
                }
            }

            var ov = monitorOverrides is not null && monitorOverrides.TryGetValue(info.Id, out var o)
                ? o
                : MonitorControlOverride.Auto;
            ResolveChannels(info, globalMode, ov, out bool useHwB, out bool useSwB, out bool useHwC, out bool useSwC);

            lock (_stateLock)
            {
                if (_adjustments.TryGetValue(info.Id, out var existing)
                    && System.Math.Abs(existing.Brightness - 100.0) < 0.05
                    && System.Math.Abs(existing.Contrast - 50.0) < 0.05
                    && !existing.HasSoftwareColorAdjustments(false, false))
                {
                    if (useHwB && !useSwB) existing.Brightness = info.InitialHardwareBrightness;
                    if (useHwC && !useSwC) existing.Contrast = info.InitialHardwareContrast;
                }
            }
        }
    }

    public static void ResolveChannels(
        MonitorInfo monitor,
        ControlMode globalMode,
        MonitorControlOverride perMonitorOverride,
        out bool useHwBrightness,
        out bool useSwBrightness,
        out bool useHwContrast,
        out bool useSwContrast)
    {
        ControlMode effective = perMonitorOverride switch
        {
            MonitorControlOverride.Software => ControlMode.SoftwareOnly,
            MonitorControlOverride.Hardware => ControlMode.HardwareOnly,
            MonitorControlOverride.HybridBoth => ControlMode.HybridBoth,
            _ => globalMode
        };

        switch (effective)
        {
            case ControlMode.SoftwareOnly:
                useHwBrightness = false;
                useSwBrightness = true;
                useHwContrast = false;
                useSwContrast = true;
                break;

            case ControlMode.HardwareOnly:
                useHwBrightness = monitor.HasAnyHardwareBrightness;
                useSwBrightness = false;
                useHwContrast = monitor.HasAnyHardwareContrast;
                useSwContrast = false;
                break;

            case ControlMode.HybridBoth:
                useHwBrightness = monitor.HasAnyHardwareBrightness;
                useSwBrightness = true;
                useHwContrast = monitor.HasAnyHardwareContrast;
                useSwContrast = true;
                break;

            case ControlMode.Auto:
            default:
                useHwBrightness = monitor.HasReliableHardwareBrightness;
                useSwBrightness = !useHwBrightness;
                useHwContrast = monitor.HasReliableHardwareContrast;
                useSwContrast = !useHwContrast;
                break;
        }
    }

    public static string GetEffectiveBadge(MonitorInfo monitor, ControlMode globalMode, MonitorControlOverride ov)
    {
        ResolveChannels(monitor, globalMode, ov, out bool hwB, out bool swB, out bool hwC, out _);
        if (monitor.IsHdrActive && swB) return "HDR+DWM";
        if (monitor.SupportsWmiBrightness && hwB && swB) return "WMI+GPU";
        if (monitor.SupportsWmiBrightness && hwB) return "WMI";
        if (hwB && swB) return "Gibrid";
        if (hwB && hwC) return "DDC/CI";
        if (hwB) return "DDC+GPU";
        return "GPU LUT";
    }

    public MonitorAdjustment GetAdjustment(string monitorId)
    {
        lock (_stateLock)
        {
            if (_adjustments.TryGetValue(monitorId, out var adj))
            {
                return adj.Clone();
            }
        }
        return MonitorAdjustment.CreateNeutral();
    }

    public void ApplyAdjustment(
        string monitorId,
        MonitorAdjustment adjustment,
        ControlMode globalMode,
        MonitorControlOverride perMonitorOverride = MonitorControlOverride.Auto)
    {
        if (_disposed) return;

        MonitorInfo? monitor;
        var clamped = adjustment.Clone();
        clamped.Clamp();

        lock (_stateLock)
        {
            monitor = _monitors.FirstOrDefault(m => string.Equals(m.Id, monitorId, StringComparison.OrdinalIgnoreCase));
            if (monitor is null) return;

            _adjustments[monitor.Id] = clamped;
            _globalSaturation = clamped.Saturation;
            _globalFilterMode = clamped.FilterMode;
        }

        ResolveChannels(monitor, globalMode, perMonitorOverride, out bool useHwB, out bool useSwB, out bool useHwC, out bool useSwC);
        bool allowSoftware = globalMode != ControlMode.HardwareOnly && perMonitorOverride != MonitorControlOverride.Hardware;

        // 1. Hardware Brightness (WMI / DDC-CI — async background queue, never blocks 120fps slider)
        int hwBrightnessValue = System.Math.Clamp((int)System.Math.Round(clamped.Brightness), 0, 100);
        bool driveExtremeHardware = allowSoftware
            && monitor.HasAnyHardwareBrightness
            && (clamped.Brightness <= 0.5 || clamped.Brightness >= MonitorAdjustment.NaturalBrightness - 0.5);

        if (useHwB || driveExtremeHardware)
        {
            if (monitor.SupportsWmiBrightness)
            {
                _wmi.QueueSetBrightness(monitor.WmiInstanceName, hwBrightnessValue);
            }
            else if (monitor.SupportsDdcBrightness)
            {
                _ddc.QueueSetBrightness(monitor.Id, hwBrightnessValue);
            }
        }

        // 2. Hardware Contrast (DDC-CI)
        if (useHwC && monitor.SupportsDdcContrast)
        {
            _ddc.QueueSetContrast(monitor.Id, System.Math.Clamp((int)System.Math.Round(clamped.Contrast), 0, 100));
        }

        // 3. Per-Monitor Full-Range Continuous GPU LUT (+ HDR/GDI-fail fallback to DWM Matrix + Overlay)
        if (allowSoftware)
        {
            bool needsGamma = clamped.HasSoftwareColorAdjustments(
                contrastHandledByHardwareOnly: !useSwC,
                brightnessHandledByHardwareOnly: !useSwB);

            if (!needsGamma)
            {
                if (monitor.SupportsGammaRamp)
                {
                    _gamma.RestoreInitialRamp(monitor.DeviceName);
                }
                lock (_stateLock) { _gammaFallbackFlags[monitor.Id] = false; }
                DimmerOverlayChanged?.Invoke(monitor, 0.0);
            }
            else
            {
                var gammaResult = GammaRampCalculator.Calculate(
                    clamped,
                    applySoftwareBrightness: useSwB,
                    applySoftwareContrast: useSwC,
                    baselineRamp: _gamma.GetInitialRamp(monitor.DeviceName));

                // When Windows HDR is active, GDI SetDeviceGammaRamp is often ignored by the compositor;
                // use DWM Magnification Matrix + per-monitor Overlay cleanly alongside Gamma!
                GammaApplyOutcome outcome = (monitor.SupportsGammaRamp && !monitor.IsHdrActive)
                    ? _gamma.ApplyCalculatedRamp(monitor.DeviceName, gammaResult)
                    : GammaApplyOutcome.Failed;

                bool needsDwmFallback = outcome == GammaApplyOutcome.Failed;
                lock (_stateLock) { _gammaFallbackFlags[monitor.Id] = needsDwmFallback; }

                double overlayOpacity = outcome switch
                {
                    GammaApplyOutcome.FullRangeApplied => 0.0,
                    GammaApplyOutcome.GdiSafeApplied => gammaResult.FallbackOverlayOpacity,
                    _ => useSwB
                        ? (clamped.Brightness <= 0.05
                            ? 0.995
                            : System.Math.Clamp(1.0 - System.Math.Pow(System.Math.Min(clamped.Brightness, 100.0) / 100.0, 1.12), 0.0, 0.995))
                        : 0.0
                };

                DimmerOverlayChanged?.Invoke(monitor, overlayOpacity);
            }
        }
        else
        {
            if (monitor.SupportsGammaRamp)
            {
                _gamma.RestoreInitialRamp(monitor.DeviceName);
            }
            lock (_stateLock) { _gammaFallbackFlags[monitor.Id] = false; }
            DimmerOverlayChanged?.Invoke(monitor, 0.0);
        }

        // 4. DWM Magnification 5x5 Color Matrix (Saturation, Grayscale/Sepia/Invert, and HDR/gamma-fail fallback)
        ApplyGlobalColorMatrix(clamped, monitor, allowSoftware, useSwB, useSwC);
    }

    private void ApplyGlobalColorMatrix(
        MonitorAdjustment activeAdjustment,
        MonitorInfo activeMonitor,
        bool allowSoftware,
        bool useSwBrightness,
        bool useSwContrast)
    {
        if (!allowSoftware)
        {
            _magnification.Reset();
            return;
        }

        bool useFallback;
        double sat;
        ColorFilterMode filter;
        lock (_stateLock)
        {
            useFallback = _gammaFallbackFlags.TryGetValue(activeMonitor.Id, out bool failed) && failed;
            sat = _globalSaturation;
            filter = _globalFilterMode;
        }

        var matrix = ColorMatrixCalculator.BuildMatrix(
            sat,
            filter,
            useFallback ? activeAdjustment : null,
            // If per-monitor DimmerOverlay handles brightness on HDR/gamma-fail, avoid double-darkening in Matrix
            fallbackApplyBrightness: useFallback && activeAdjustment.Brightness > MonitorAdjustment.NaturalBrightness,
            fallbackApplyContrast: useFallback && useSwContrast);

        _magnification.ApplyMatrix(matrix);
    }

    public MonitorAdjustment ResetMonitor(
        string monitorId,
        ControlMode globalMode,
        MonitorControlOverride perMonitorOverride = MonitorControlOverride.Auto,
        bool resetHardwareToInitial = true)
    {
        MonitorInfo? monitor;
        lock (_stateLock)
        {
            monitor = _monitors.FirstOrDefault(m => string.Equals(m.Id, monitorId, StringComparison.OrdinalIgnoreCase));
        }
        if (monitor is null) return MonitorAdjustment.CreateNeutral();

        ResolveChannels(monitor, globalMode, perMonitorOverride, out bool useHwB, out bool useSwB, out bool useHwC, out bool useSwC);

        double targetBrightness = (useHwB && !useSwB)
            ? (resetHardwareToInitial ? monitor.InitialHardwareBrightness : GetAdjustment(monitor.Id).Brightness)
            : MonitorAdjustment.NaturalBrightness;
        double targetContrast = (useHwC && !useSwC)
            ? (resetHardwareToInitial ? monitor.InitialHardwareContrast : GetAdjustment(monitor.Id).Contrast)
            : 50.0;

        var neutral = MonitorAdjustment.CreateNeutral(targetBrightness, targetContrast);
        lock (_stateLock)
        {
            _globalSaturation = 100.0;
            _globalFilterMode = ColorFilterMode.Normal;
        }

        if (monitor.SupportsGammaRamp)
        {
            _gamma.RestoreInitialRamp(monitor.DeviceName);
        }
        DimmerOverlayChanged?.Invoke(monitor, 0.0);

        ApplyAdjustment(monitor.Id, neutral, globalMode, perMonitorOverride);
        return neutral;
    }

    public void ReapplyAllActive(ControlMode globalMode, IReadOnlyDictionary<string, MonitorControlOverride>? overrides = null)
    {
        if (_disposed) return;

        List<(MonitorInfo Monitor, MonitorAdjustment Adj)> items;
        lock (_stateLock)
        {
            items = _monitors
                .Where(m => _adjustments.ContainsKey(m.Id))
                .Select(m => (m, _adjustments[m.Id].Clone()))
                .ToList();
        }

        foreach (var (mon, adj) in items)
        {
            var ov = overrides is not null && overrides.TryGetValue(mon.Id, out var o) ? o : MonitorControlOverride.Auto;
            ApplyAdjustment(mon.Id, adj, globalMode, ov);
        }
    }

    public void EnforceWatchdog()
    {
        if (_disposed) return;
        _gamma.EnforceWatchdog();
    }

    public void ResetAllSoftware()
    {
        List<MonitorInfo> mons;
        lock (_stateLock)
        {
            _globalSaturation = 100.0;
            _globalFilterMode = ColorFilterMode.Normal;
            mons = _monitors.ToList();
        }
        _magnification.Reset();
        _gamma.RestoreAll();
        foreach (var m in mons)
        {
            DimmerOverlayChanged?.Invoke(m, 0.0);
        }
    }

    public void ResetAll(
        ControlMode globalMode,
        IReadOnlyDictionary<string, MonitorControlOverride>? overrides = null,
        bool resetHardwareToInitial = true)
    {
        List<MonitorInfo> mons;
        lock (_stateLock)
        {
            _globalSaturation = 100.0;
            _globalFilterMode = ColorFilterMode.Normal;
            mons = _monitors.ToList();
        }
        foreach (var monitor in mons)
        {
            var ov = overrides is not null && overrides.TryGetValue(monitor.Id, out var o)
                ? o
                : MonitorControlOverride.Auto;
            ResetMonitor(monitor.Id, globalMode, ov, resetHardwareToInitial);
        }
        _magnification.Reset();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (RestoreSoftwareOnDispose)
        {
            ResetAllSoftware();
            _gamma.Dispose();
        }
        _magnification.Dispose();
        _ddc.Dispose();
    }
}
