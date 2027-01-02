using System.Diagnostics;
using System.Windows.Media;
using BrightScreen.Core.Models;

namespace BrightScreen.Services;

/// <summary>
/// VSync-driven display transition animator that smoothly cross-fades monitor brightness,
/// contrast, color temperature, gamma, RGB gains, and saturation on presets, hotkeys, and reset.
/// Auto-unhooks CompositionTarget.Rendering when idle (0% background CPU).
/// </summary>
public sealed class DisplayTransitionAnimator : IDisposable
{
    private sealed class TrackedTransition
    {
        public required MonitorAdjustment From { get; init; }
        public required MonitorAdjustment To { get; init; }
        public required double DurationSeconds { get; init; }
        public required long StartTicks { get; init; }
        public required Action<MonitorAdjustment> OnFrame { get; init; }
        public Action? OnCompleted { get; init; }
    }

    private readonly Dictionary<string, TrackedTransition> _active = new(StringComparer.OrdinalIgnoreCase);
    private bool _hooked;

    public void StartTransition(
        string monitorId,
        MonitorAdjustment from,
        MonitorAdjustment to,
        double durationMs,
        Action<MonitorAdjustment> onFrame,
        Action? onCompleted = null)
    {
        if (durationMs <= 1 || from.IsCloseTo(to))
        {
            _active.Remove(monitorId);
            onFrame(to.Clone());
            onCompleted?.Invoke();
            if (_active.Count == 0) Unhook();
            return;
        }

        _active[monitorId] = new TrackedTransition
        {
            From = from.Clone(),
            To = to.Clone(),
            DurationSeconds = durationMs / 1000.0,
            StartTicks = Stopwatch.GetTimestamp(),
            OnFrame = onFrame,
            OnCompleted = onCompleted
        };

        Hook();
    }

    public void Cancel(string monitorId)
    {
        _active.Remove(monitorId);
        if (_active.Count == 0) Unhook();
    }

    public void CancelAll()
    {
        _active.Clear();
        Unhook();
    }

    private void Hook()
    {
        if (_hooked) return;
        _hooked = true;
        CompositionTarget.Rendering += OnRender;
    }

    private void Unhook()
    {
        if (!_hooked) return;
        _hooked = false;
        CompositionTarget.Rendering -= OnRender;
    }

    private void OnRender(object? sender, EventArgs e)
    {
        if (_active.Count == 0)
        {
            Unhook();
            return;
        }

        long now = Stopwatch.GetTimestamp();
        List<string>? finished = null;

        foreach (var (id, tr) in _active.ToList())
        {
            double elapsed = (now - tr.StartTicks) / (double)Stopwatch.Frequency;
            double rawT = System.Math.Clamp(elapsed / tr.DurationSeconds, 0.0, 1.0);
            // Smooth cubic ease-out: 1 - (1 - t)^3
            double eased = 1.0 - System.Math.Pow(1.0 - rawT, 3.0);

            var frame = MonitorAdjustment.Lerp(tr.From, tr.To, eased);
            tr.OnFrame(frame);

            if (rawT >= 1.0)
            {
                finished ??= new List<string>();
                finished.Add(id);
                tr.OnCompleted?.Invoke();
            }
        }

        if (finished is not null)
        {
            foreach (string id in finished) _active.Remove(id);
        }

        if (_active.Count == 0)
        {
            Unhook();
        }
    }

    public void Dispose()
    {
        CancelAll();
    }
}
