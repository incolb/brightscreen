using System.Management;

namespace BrightScreen.Core.Native;

/// <summary>
/// Controls laptop/integrated panel backlight brightness through Windows WMI (root\wmi).
/// Gracefully reports unavailable on desktop systems without throwing.
/// </summary>
public sealed class WmiBrightnessBackend
{
    public sealed record WmiDisplayReading(string InstanceName, int CurrentBrightness);

    private readonly object _lock = new();
    private readonly Dictionary<string, int> _pendingWrites = new(StringComparer.OrdinalIgnoreCase);
    private bool _workerRunning;

    public List<WmiDisplayReading> QueryDisplays()
    {
        var list = new List<WmiDisplayReading>();
        try
        {
            var scope = new ManagementScope(@"\\.\root\wmi");
            var query = new ObjectQuery("SELECT InstanceName, CurrentBrightness FROM WmiMonitorBrightness");
            using var searcher = new ManagementObjectSearcher(scope, query);
            using var results = searcher.Get();
            foreach (ManagementObject obj in results)
            {
                string instance = obj["InstanceName"]?.ToString() ?? string.Empty;
                int brightness = Convert.ToInt32(obj["CurrentBrightness"] ?? 100);
                if (!string.IsNullOrWhiteSpace(instance))
                {
                    list.Add(new WmiDisplayReading(instance, System.Math.Clamp(brightness, 0, 100)));
                }
            }
        }
        catch
        {
            // Desktop PCs and some VMs do not expose WmiMonitorBrightness
        }
        return list;
    }

    public void QueueSetBrightness(string instanceName, int brightnessPercent)
    {
        int clamped = System.Math.Clamp(brightnessPercent, 0, 100);
        lock (_lock)
        {
            _pendingWrites[instanceName] = clamped;
            if (!_workerRunning)
            {
                _workerRunning = true;
                _ = Task.Run(DrainQueueAsync);
            }
        }
    }

    public bool SetBrightnessImmediate(string instanceName, int brightnessPercent)
    {
        try
        {
            byte level = (byte)System.Math.Clamp(brightnessPercent, 0, 100);
            var scope = new ManagementScope(@"\\.\root\wmi");
            var query = new ObjectQuery("SELECT * FROM WmiMonitorBrightnessMethods");
            using var searcher = new ManagementObjectSearcher(scope, query);
            using var results = searcher.Get();
            foreach (ManagementObject obj in results)
            {
                string inst = obj["InstanceName"]?.ToString() ?? string.Empty;
                if (string.IsNullOrEmpty(instanceName) || string.Equals(inst, instanceName, StringComparison.OrdinalIgnoreCase))
                {
                    obj.InvokeMethod("WmiSetBrightness", new object[] { 1u, level });
                    return true;
                }
            }
        }
        catch
        {
            // Ignore transient WMI errors
        }
        return false;
    }

    private async Task DrainQueueAsync()
    {
        while (true)
        {
            List<KeyValuePair<string, int>> batch;
            lock (_lock)
            {
                if (_pendingWrites.Count == 0)
                {
                    _workerRunning = false;
                    return;
                }
                batch = _pendingWrites.ToList();
                _pendingWrites.Clear();
            }

            foreach (var (instance, value) in batch)
            {
                SetBrightnessImmediate(instance, value);
            }

            await Task.Delay(25).ConfigureAwait(false);
        }
    }
}
