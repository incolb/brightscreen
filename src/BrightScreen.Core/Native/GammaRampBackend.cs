using System.Collections.Concurrent;
using BrightScreen.Core.Math;

namespace BrightScreen.Core.Native;

public enum GammaApplyOutcome
{
    Failed = 0,
    FullRangeApplied = 1,
    GdiSafeApplied = 2
}

/// <summary>
/// Manages per-monitor GDI32 16-bit GPU gamma ramps.
/// Attempts full-range GPU LUT dimming first (0% overlay, silky 60 FPS across 12%..100%),
/// automatically falling back to GDI-safe clamped ramp when Windows enforces the default GDI limit.
/// Also provides a lightweight watchdog check to restore ramps if Windows/games silently reset them.
/// </summary>
public sealed class GammaRampBackend : IDisposable
{
    private readonly ConcurrentDictionary<string, ushort[]> _initialRamps = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, ushort[]> _activeExpectedRamps = new(StringComparer.OrdinalIgnoreCase);

    public bool CaptureInitialRamp(string deviceName)
    {
        if (string.IsNullOrWhiteSpace(deviceName)) return false;

        IntPtr hdc = Win32DisplayApi.CreateDC("DISPLAY", deviceName, null, IntPtr.Zero);
        if (hdc == IntPtr.Zero) return false;

        try
        {
            var ramp = new ushort[768];
            if (!Win32DisplayApi.GetDeviceGammaRamp(hdc, ramp))
            {
                return false;
            }

            // Only store as baseline if it looks like a full-brightness calibration rather than
            // a previously dimmed/stuck ramp from an earlier crashed session.
            var healthyBaseline = GammaRampCalculator.IsHealthyBaselineRamp(ramp)
                ? ramp
                : GammaRampCalculator.CreateIdentityRamp();

            _initialRamps.TryAdd(deviceName, healthyBaseline);
            return true;
        }
        finally
        {
            Win32DisplayApi.DeleteDC(hdc);
        }
    }

    public ushort[]? GetInitialRamp(string deviceName)
    {
        return _initialRamps.TryGetValue(deviceName, out var ramp) ? ramp : null;
    }

    public GammaApplyOutcome ApplyCalculatedRamp(string deviceName, GammaRampResult result)
    {
        if (string.IsNullOrWhiteSpace(deviceName)) return GammaApplyOutcome.Failed;

        // Fast-path: skip redundant kernel GDI driver transitions if identical ramp is already active
        if (_activeExpectedRamps.TryGetValue(deviceName, out var activeRamp))
        {
            if (RampsEqual(activeRamp, result.FullRangeRamp))
                return GammaApplyOutcome.FullRangeApplied;
            if (RampsEqual(activeRamp, result.GdiSafeRamp))
                return GammaApplyOutcome.GdiSafeApplied;
        }

        IntPtr hdc = Win32DisplayApi.CreateDC("DISPLAY", deviceName, null, IntPtr.Zero);
        if (hdc == IntPtr.Zero) return GammaApplyOutcome.Failed;

        try
        {
            // 1. Try exact full-range GPU LUT ramp first (works natively on GdiIcmGammaRange=256 & most modern GPUs)
            if (Win32DisplayApi.SetDeviceGammaRamp(hdc, result.FullRangeRamp))
            {
                _activeExpectedRamps[deviceName] = result.FullRangeRamp;
                return GammaApplyOutcome.FullRangeApplied;
            }

            // 2. Fallback to GDI-safe clamped ramp (paired with dimmer overlay by DisplayEngine)
            if (Win32DisplayApi.SetDeviceGammaRamp(hdc, result.GdiSafeRamp))
            {
                _activeExpectedRamps[deviceName] = result.GdiSafeRamp;
                return GammaApplyOutcome.GdiSafeApplied;
            }

            // 3. Final gentle blend inside GDI guard
            var gentler = GammaRampCalculator.ProjectToGdiSafeRamp(result.GdiSafeRamp, 0.20);
            if (Win32DisplayApi.SetDeviceGammaRamp(hdc, gentler))
            {
                _activeExpectedRamps[deviceName] = gentler;
                return GammaApplyOutcome.GdiSafeApplied;
            }

            return GammaApplyOutcome.Failed;
        }
        finally
        {
            Win32DisplayApi.DeleteDC(hdc);
        }
    }

    public bool RestoreInitialRamp(string deviceName)
    {
        if (string.IsNullOrWhiteSpace(deviceName)) return false;

        _activeExpectedRamps.TryRemove(deviceName, out _);

        var baseline = _initialRamps.TryGetValue(deviceName, out var saved) && GammaRampCalculator.IsHealthyBaselineRamp(saved)
            ? saved
            : GammaRampCalculator.CreateIdentityRamp();

        IntPtr hdc = Win32DisplayApi.CreateDC("DISPLAY", deviceName, null, IntPtr.Zero);
        if (hdc == IntPtr.Zero) return false;

        try
        {
            return Win32DisplayApi.SetDeviceGammaRamp(hdc, baseline);
        }
        finally
        {
            Win32DisplayApi.DeleteDC(hdc);
        }
    }

    /// <summary>
    /// Verifies that active custom gamma ramps have not been silently wiped by Windows Night Light,
    /// UAC prompts, or fullscreen DirectX apps, and gently reapplies them if reset.
    /// </summary>
    public void EnforceWatchdog()
    {
        foreach (var (deviceName, expected) in _activeExpectedRamps)
        {
            IntPtr hdc = Win32DisplayApi.CreateDC("DISPLAY", deviceName, null, IntPtr.Zero);
            if (hdc == IntPtr.Zero) continue;

            try
            {
                var current = new ushort[768];
                if (Win32DisplayApi.GetDeviceGammaRamp(hdc, current) && !GammaRampCalculator.AreRampsClose(current, expected))
                {
                    Win32DisplayApi.SetDeviceGammaRamp(hdc, expected);
                }
            }
            catch { }
            finally
            {
                Win32DisplayApi.DeleteDC(hdc);
            }
        }
    }

    public void PruneDisconnected(IEnumerable<string> activeDeviceNames)
    {
        var active = new HashSet<string>(activeDeviceNames, StringComparer.OrdinalIgnoreCase);
        foreach (var dev in _activeExpectedRamps.Keys.ToList())
        {
            if (!active.Contains(dev))
            {
                _activeExpectedRamps.TryRemove(dev, out _);
            }
        }
    }

    private static bool RampsEqual(ushort[] a, ushort[] b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a.Length != b.Length) return false;
        return a.AsSpan().SequenceEqual(b.AsSpan());
    }

    public void RestoreAll()
    {
        _activeExpectedRamps.Clear();
        foreach (var deviceName in _initialRamps.Keys)
        {
            try
            {
                RestoreInitialRamp(deviceName);
            }
            catch { }
        }
    }

    public void Dispose()
    {
        RestoreAll();
    }
}
