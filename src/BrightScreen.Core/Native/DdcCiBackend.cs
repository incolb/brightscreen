using System.Collections.Concurrent;

namespace BrightScreen.Core.Native;

/// <summary>
/// Controls external monitors via DDC/CI (dxva2.dll) with capability verification and an async
/// coalescing command queue so dragging UI sliders never freezes the UI or floods the I2C bus.
/// Distinguishes between verified DDC/CI monitors (GetMonitorCapabilities confirms MC_CAPS_*)
/// and unverified monitors that report stub/locked VCP registers without visibly changing backlight.
/// </summary>
public sealed class DdcCiBackend : IDisposable
{
    public sealed record DdcProbeResult(
        string Description,
        bool SupportsBrightness,
        bool BrightnessVerified,
        uint BrightnessMin,
        uint BrightnessCurrent,
        uint BrightnessMax,
        bool SupportsContrast,
        bool ContrastVerified,
        uint ContrastMin,
        uint ContrastCurrent,
        uint ContrastMax);

    private sealed class MonitorSession : IDisposable
    {
        public IntPtr HMonitor { get; }
        public Win32DisplayApi.PHYSICAL_MONITOR[] Handles { get; private set; }
        public uint BrightnessMin { get; set; }
        public uint BrightnessMax { get; set; } = 100;
        public uint ContrastMin { get; set; }
        public uint ContrastMax { get; set; } = 100;

        public readonly object SyncLock = new();
        public int? PendingBrightness;
        public int? PendingContrast;
        public bool WorkerActive;

        public MonitorSession(IntPtr hMonitor, Win32DisplayApi.PHYSICAL_MONITOR[] handles)
        {
            HMonitor = hMonitor;
            Handles = handles;
        }

        public bool ReacquireHandles()
        {
            DisposeHandles();
            if (!Win32DisplayApi.GetNumberOfPhysicalMonitorsFromHMONITOR(HMonitor, out uint count) || count == 0)
            {
                return false;
            }
            var arr = new Win32DisplayApi.PHYSICAL_MONITOR[count];
            if (!Win32DisplayApi.GetPhysicalMonitorsFromHMONITOR(HMonitor, count, arr))
            {
                return false;
            }
            Handles = arr;
            return true;
        }

        private void DisposeHandles()
        {
            if (Handles.Length > 0)
            {
                try
                {
                    Win32DisplayApi.DestroyPhysicalMonitors((uint)Handles.Length, Handles);
                }
                catch { }
                Handles = Array.Empty<Win32DisplayApi.PHYSICAL_MONITOR>();
            }
        }

        public void Dispose() => DisposeHandles();
    }

    private readonly ConcurrentDictionary<string, MonitorSession> _sessions = new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;

    public DdcProbeResult? ProbeAndRegister(string monitorId, IntPtr hMonitor)
    {
        if (hMonitor == IntPtr.Zero) return null;

        if (!Win32DisplayApi.GetNumberOfPhysicalMonitorsFromHMONITOR(hMonitor, out uint count) || count == 0)
        {
            return null;
        }

        var handles = new Win32DisplayApi.PHYSICAL_MONITOR[count];
        if (!Win32DisplayApi.GetPhysicalMonitorsFromHMONITOR(hMonitor, count, handles))
        {
            return null;
        }

        IntPtr primaryPhys = handles[0].hPhysicalMonitor;
        string desc = handles[0].szPhysicalMonitorDescription?.Trim() ?? string.Empty;

        bool capsOk = Win32DisplayApi.GetMonitorCapabilities(primaryPhys, out uint caps, out _);
        bool bOk = Win32DisplayApi.GetMonitorBrightness(primaryPhys, out uint bMin, out uint bCur, out uint bMax) && bMax > bMin;
        bool cOk = Win32DisplayApi.GetMonitorContrast(primaryPhys, out uint cMin, out uint cCur, out uint cMax) && cMax > cMin;

        if (!bOk && !cOk)
        {
            try { Win32DisplayApi.DestroyPhysicalMonitors(count, handles); } catch { }
            return null;
        }

        // Only consider DDC/CI verified for automatic hardware-only takeover when the monitor's
        // MCCS capabilities string explicitly advertises brightness/contrast support.
        // Monitors that fail GetMonitorCapabilities frequently ignore VCP brightness visually
        // (e.g. locked by Eco/sRGB/DCR picture mode or stubbed HDMI scaler).
        bool bVerified = bOk && capsOk && (caps & Win32DisplayApi.MC_CAPS_BRIGHTNESS) != 0;
        bool cVerified = cOk && capsOk && (caps & Win32DisplayApi.MC_CAPS_CONTRAST) != 0;

        var session = new MonitorSession(hMonitor, handles)
        {
            BrightnessMin = bOk ? bMin : 0,
            BrightnessMax = bOk ? bMax : 100,
            ContrastMin = cOk ? cMin : 0,
            ContrastMax = cOk ? cMax : 100
        };

        if (_sessions.TryRemove(monitorId, out var oldSession))
        {
            oldSession.Dispose();
        }
        _sessions[monitorId] = session;

        return new DdcProbeResult(
            desc,
            bOk, bVerified, bMin, bCur, bMax,
            cOk, cVerified, cMin, cCur, cMax);
    }

    public void QueueSetBrightness(string monitorId, int percent)
    {
        if (_disposed || !_sessions.TryGetValue(monitorId, out var session)) return;

        lock (session.SyncLock)
        {
            session.PendingBrightness = System.Math.Clamp(percent, 0, 100);
            if (!session.WorkerActive)
            {
                session.WorkerActive = true;
                _ = Task.Run(() => ProcessMonitorQueueAsync(session));
            }
        }
    }

    public void QueueSetContrast(string monitorId, int percent)
    {
        if (_disposed || !_sessions.TryGetValue(monitorId, out var session)) return;

        lock (session.SyncLock)
        {
            session.PendingContrast = System.Math.Clamp(percent, 0, 100);
            if (!session.WorkerActive)
            {
                session.WorkerActive = true;
                _ = Task.Run(() => ProcessMonitorQueueAsync(session));
            }
        }
    }

    private async Task ProcessMonitorQueueAsync(MonitorSession session)
    {
        while (!_disposed)
        {
            int? targetB;
            int? targetC;

            lock (session.SyncLock)
            {
                targetB = session.PendingBrightness;
                targetC = session.PendingContrast;
                session.PendingBrightness = null;
                session.PendingContrast = null;

                if (targetB is null && targetC is null)
                {
                    session.WorkerActive = false;
                    return;
                }
            }

            if (targetB is int bPercent)
            {
                uint rawB = MapPercent(bPercent, session.BrightnessMin, session.BrightnessMax);
                ApplyWithRetry(session, h => Win32DisplayApi.SetMonitorBrightness(h, rawB));
            }

            if (targetC is int cPercent)
            {
                uint rawC = MapPercent(cPercent, session.ContrastMin, session.ContrastMax);
                ApplyWithRetry(session, h => Win32DisplayApi.SetMonitorContrast(h, rawC));
            }

            await Task.Delay(40).ConfigureAwait(false);
        }
    }

    private static void ApplyWithRetry(MonitorSession session, Func<IntPtr, bool> action)
    {
        if (session.Handles.Length == 0 && !session.ReacquireHandles())
        {
            return;
        }

        if (session.Handles.Length == 0) return;

        bool ok = action(session.Handles[0].hPhysicalMonitor);
        if (!ok)
        {
            Thread.Sleep(35);
            if (session.ReacquireHandles() && session.Handles.Length > 0)
            {
                action(session.Handles[0].hPhysicalMonitor);
            }
        }
    }

    public static uint MapPercent(int percent, uint min, uint max)
    {
        if (max <= min) return min;
        double ratio = System.Math.Clamp(percent, 0, 100) / 100.0;
        return min + (uint)System.Math.Round(ratio * (max - min));
    }

    public static int NormalizeToPercent(uint value, uint min, uint max)
    {
        if (max <= min) return 50;
        double ratio = (double)(value - min) / (max - min);
        return System.Math.Clamp((int)System.Math.Round(ratio * 100.0), 0, 100);
    }

    public void Clear()
    {
        foreach (var key in _sessions.Keys.ToList())
        {
            if (_sessions.TryRemove(key, out var session))
            {
                session.Dispose();
            }
        }
    }

    public void Dispose()
    {
        _disposed = true;
        Clear();
    }
}
