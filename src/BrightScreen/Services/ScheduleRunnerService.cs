using System.Windows.Threading;
using BrightScreen.Core.Models;
using BrightScreen.Core.Services;

namespace BrightScreen.Services;

/// <summary>
/// Evaluates the Day/Night schedule every 30 seconds and applies smooth transitions ONLY when
/// the scheduled values actually change — never fighting or overwriting the user's manual slider edits.
/// </summary>
public sealed class ScheduleRunnerService : IDisposable
{
    private readonly DispatcherTimer _timer;
    private Func<AppSettings>? _settingsProvider;
    private Action<ScheduleSnapshot>? _onTick;

    private ScheduleSnapshot? _lastApplied;
    private bool _manuallyOverridden;
    private bool? _overrideStartedInNight;

    public ScheduleRunnerService()
    {
        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(30)
        };
        _timer.Tick += (_, _) => EvaluateNow(forceApply: false);
    }

    public void Configure(Func<AppSettings> settingsProvider, Action<ScheduleSnapshot> onTick)
    {
        _settingsProvider = settingsProvider;
        _onTick = onTick;
    }

    public void SetEnabled(bool enabled)
    {
        if (enabled)
        {
            _manuallyOverridden = false;
            _overrideStartedInNight = null;
            _lastApplied = null;
            EvaluateNow(forceApply: true);
            if (!_timer.IsEnabled) _timer.Start();
        }
        else
        {
            if (_timer.IsEnabled) _timer.Stop();
            _lastApplied = null;
            _manuallyOverridden = false;
            _overrideStartedInNight = null;
        }
    }

    public void NotifyManualUserChange()
    {
        if (!_timer.IsEnabled || _settingsProvider is null) return;
        var settings = _settingsProvider();
        if (!settings.ScheduleEnabled) return;

        var current = ScheduleCalculator.Evaluate(settings, TimeOnly.FromDateTime(DateTime.Now));
        _manuallyOverridden = true;
        _overrideStartedInNight = current.IsNightActive;
    }

    public void EvaluateNow(bool forceApply = false)
    {
        if (_settingsProvider is null || _onTick is null) return;
        var settings = _settingsProvider();
        if (!settings.ScheduleEnabled) return;

        var snapshot = ScheduleCalculator.Evaluate(settings, TimeOnly.FromDateTime(DateTime.Now));

        // If the user manually dragged sliders, respect their choice until the day/night phase flips
        if (_manuallyOverridden && !forceApply)
        {
            if (_overrideStartedInNight.HasValue && snapshot.IsNightActive != _overrideStartedInNight.Value)
            {
                _manuallyOverridden = false;
                _overrideStartedInNight = null;
            }
            else
            {
                return;
            }
        }

        if (!forceApply && _lastApplied is not null
            && _lastApplied.Brightness == snapshot.Brightness
            && _lastApplied.Contrast == snapshot.Contrast
            && _lastApplied.ColorTemperatureK == snapshot.ColorTemperatureK)
        {
            return;
        }

        _lastApplied = snapshot;
        _onTick(snapshot);
    }

    public void Dispose()
    {
        _timer.Stop();
    }
}
