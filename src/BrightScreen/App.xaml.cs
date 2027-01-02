using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using BrightScreen.Core.Native;
using BrightScreen.Core.Services;
using BrightScreen.Services;
using BrightScreen.ViewModels;
using BrightScreen.Views;

namespace BrightScreen;

public partial class App : System.Windows.Application
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

    public const string AppUserModelId = "BrightScreen.DisplayControl";
    private const string SingleInstanceMutexName = @"Local\BrightScreen_SingleInstance_Mutex_v1";
    private const string SingleInstanceEventName = @"Local\BrightScreen_ShowFlyout_Event_v1";

    private Mutex? _singleInstanceMutex;
    private EventWaitHandle? _showFlyoutEvent;
    private CancellationTokenSource? _ipcCts;

    private DisplayEngine? _engine;
    private SettingsStore? _settingsStore;
    private MainViewModel? _viewModel;
    private TrayIconService? _trayService;
    private DimmerOverlayService? _overlayService;
    private GlobalHotkeyService? _hotkeyService;
    private ScheduleRunnerService? _scheduleService;
    private AutoUpdateService? _updateService;
    private DispatcherTimer? _watchdogTimer;
    private DispatcherTimer? _periodicUpdateTimer;
    private MainFlyoutWindow? _flyoutWindow;
    private OsdWindow? _osdWindow;
    private SettingsWindow? _settingsWindow;
    private bool _cleanedUp;
    private bool _isUpdatingRestart;
    private DateTime _lastSuccessfulUpdateCheckUtc = DateTime.MinValue;
    private int _startupRetryCount;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Register Windows AppUserModelID so BrightScreen groups cleanly as a standalone Windows app
        try { SetCurrentProcessExplicitAppUserModelID(AppUserModelId); } catch { }

        // Single-instance check (recovers cleanly from AbandonedMutexException if an earlier instance crashed)
        bool createdNew;
        try
        {
            _singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out createdNew);
        }
        catch (AbandonedMutexException)
        {
            createdNew = true;
        }
        if (!createdNew)
        {
            try
            {
                using var existingEvent = EventWaitHandle.OpenExisting(SingleInstanceEventName);
                existingEvent.Set();
            }
            catch { }
            Shutdown();
            return;
        }

        AppLogger.Info("App", $"Starting BrightScreen on Windows {Environment.OSVersion.Version}");

        _showFlyoutEvent = new EventWaitHandle(false, EventResetMode.AutoReset, SingleInstanceEventName);
        _ipcCts = new CancellationTokenSource();
        StartSecondInstanceListener(_ipcCts.Token);

        // Crash & session-end safety handlers so display colors are never left corrupted
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            LogCrash(args.ExceptionObject as Exception);
            EmergencyCleanup();
        };
        DispatcherUnhandledException += (_, args) =>
        {
            LogCrash(args.Exception);
            EmergencyCleanup();
            args.Handled = false;
        };
        SessionEnding += (_, _) => CleanupAndDispose();

        _settingsStore = new SettingsStore();
        var settings = _settingsStore.Load();
        settings.StartWithWindows = AutoStartService.IsEnabled();

        // Apply saved UI Style (Default / Monochrome-Glass) and Theme Mode (Dark / Light) before creating any window
        ThemeManager.ApplyTheme(settings.UiStyle, settings.ThemeMode);
        AppIconService.SyncWindowsShortcutsAsync(settings.AppIcon);

        _engine = new DisplayEngine();
        _overlayService = new DimmerOverlayService();
        _overlayService.OverlayBroughtToTop += KeepAppUiAboveOverlay;
        _engine.DimmerOverlayChanged += (monitor, opacity) => _overlayService.UpdateOverlay(monitor, opacity);
        _engine.ActiveMonitorsUpdated += ids => _overlayService.PruneDisconnected(ids);

        bool isUpdatedLaunch = e.Args.Any(a => string.Equals(a, "--updated", StringComparison.OrdinalIgnoreCase));
        _viewModel = new MainViewModel(_engine, _settingsStore, settings, isUpdatedLaunch);
        _flyoutWindow = new MainFlyoutWindow(_viewModel);
        MainWindow = _flyoutWindow;
        _osdWindow = new OsdWindow();

        _updateService = new AutoUpdateService();
        _viewModel.CheckForUpdatesHandler = RunUpdateCheckAsync;
        _viewModel.ApplyUpdateHandler = RunApplyAvailableUpdateAsync;

        _trayService = new TrayIconService(settings.AppIcon);
        _trayService.RebuildMenu(_viewModel.GetAllPresets());
        _trayService.ToggleFlyoutRequested += () => _flyoutWindow.ToggleNearTray();
        _trayService.ApplyPresetRequested += id => _viewModel.ApplyPresetById(id, showOsd: true);
        _trayService.RefreshMonitorsRequested += () => _viewModel.RefreshMonitors();
        _trayService.ResetAllRequested += () => _viewModel.ResetAllMonitors(showOsd: true);
        _trayService.OpenSettingsRequested += OpenSettingsWindow;
        _trayService.ExitRequested += ExitApplication;

        _viewModel.PresetsOrLanguageChanged += () => _trayService.RebuildMenu(_viewModel.GetAllPresets());
        _viewModel.AppIconChanged += variant => _trayService.UpdateIcon(variant);
        _viewModel.OsdRequested += (icon, pct, msg) => _osdWindow.ShowMessage(icon, pct, msg);
        _viewModel.SettingsOpenRequested += OpenSettingsWindow;
        _viewModel.SavePresetDialogRequested += OpenSavePresetDialog;
        _viewModel.MinimizeToTrayRequested += () => _flyoutWindow.MinimizeOrHide();

        _hotkeyService = new GlobalHotkeyService();
        _hotkeyService.Initialize(settings.HotkeysEnabled, settings.ResetHotkeyModifiers, settings.ResetHotkeyVirtualKey);
        _hotkeyService.HotkeyPressed += OnGlobalHotkey;
        _viewModel.ResetHotkeyRegistrar = (mods, vk) => _hotkeyService.UpdateResetHotkey(mods, vk);
        _viewModel.HotkeysEnabledChanged += enabled => _hotkeyService.SetEnabled(enabled);

        _scheduleService = new ScheduleRunnerService();
        _scheduleService.Configure(() => _viewModel.Settings, snapshot => _viewModel.ApplyScheduleSnapshot(snapshot));
        _scheduleService.SetEnabled(settings.ScheduleEnabled);
        _viewModel.ScheduleChanged += enabled => _scheduleService.SetEnabled(enabled);
        _viewModel.ManualAdjustmentMade += () => _scheduleService.NotifyManualUserChange();

        // Lightweight 3s Gamma LUT watchdog prevents Windows Night Light / UAC / games from wiping active ramps
        _watchdogTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _watchdogTimer.Tick += (_, _) => _engine?.EnforceWatchdog();
        _watchdogTimer.Start();

        SystemEvents.DisplaySettingsChanged += OnDisplayEnvironmentChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;
        NetworkChange.NetworkAvailabilityChanged += OnNetworkAvailabilityChanged;

        bool startMinimized = e.Args.Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));
        if (!startMinimized)
        {
            _flyoutWindow.ShowNearTray();
        }

        if (isUpdatedLaunch)
        {
            _ = Task.Delay(900).ContinueWith(_ => Dispatcher.BeginInvoke(() =>
            {
                string msg = $"{LocalizationService.Current["Osd_Updated"]} ({AutoUpdateService.CurrentVersionDisplay})";
                _osdWindow?.ShowMessage("✓", null, msg);
            }));
        }

        // 100% Automatic zero-click GitHub Releases updater:
        // - Checks 8s after launch (with 60s / 5m retry if Wi-Fi is still connecting)
        // - Checks every 30 min using ETag (304 Not Modified costs zero API quota)
        // - Also checks automatically on network reconnect and wake from sleep
        _ = Task.Delay(8000).ContinueWith(_ => Dispatcher.BeginInvoke(async () =>
        {
            await RunUpdateCheckAsync(isManual: false);
        }));

        _periodicUpdateTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(30) };
        _periodicUpdateTimer.Tick += async (_, _) =>
        {
            await RunUpdateCheckAsync(isManual: false);
        };
        _periodicUpdateTimer.Start();

        // Gentle post-startup memory trim after initial startup allocations settle
        _ = Task.Delay(4000).ContinueWith(_ =>
        {
            try { GC.Collect(2, GCCollectionMode.Optimized, blocking: false); } catch { }
        });
    }

    private void OnNetworkAvailabilityChanged(object? sender, NetworkAvailabilityEventArgs e)
    {
        if (!e.IsAvailable || _cleanedUp) return;
        if ((DateTime.UtcNow - _lastSuccessfulUpdateCheckUtc) < TimeSpan.FromMinutes(15)) return;

        _ = Task.Delay(4000).ContinueWith(_ => Dispatcher.BeginInvoke(async () =>
        {
            if (!_cleanedUp)
            {
                await RunUpdateCheckAsync(isManual: false);
            }
        }));
    }

    private async Task RunUpdateCheckAsync(bool isManual)
    {
        if (_updateService is null || _viewModel is null || _cleanedUp) return;

        var loc = LocalizationService.Current;
        var result = await _updateService.CheckForUpdateAsync();
        if (_cleanedUp) return;

        await Dispatcher.InvokeAsync(async () =>
        {
            if (result.Status == UpdateCheckStatus.UpdateAvailable && result.Release is not null)
            {
                _lastSuccessfulUpdateCheckUtc = DateTime.UtcNow;
                _startupRetryCount = 0;
                _viewModel.SetUpdateState(result.Release, $"{loc["Update_Available"]}: {result.Release.TagName}");

                // 100% automatic download, SHA-256 verification, in-place upgrade, and restart
                await RunApplyAvailableUpdateAsync();
            }
            else if (result.Status == UpdateCheckStatus.UpToDate)
            {
                _lastSuccessfulUpdateCheckUtc = DateTime.UtcNow;
                _startupRetryCount = 0;
                _viewModel.SetUpdateState(null, $"{loc["Update_UpToDate"]} ({AutoUpdateService.CurrentVersionDisplay})");
            }
            else
            {
                // Transient offline boot/sleep: retry silently after 60s, then 5m
                if (!isManual && _startupRetryCount < 2)
                {
                    _startupRetryCount++;
                    int delaySec = _startupRetryCount == 1 ? 60 : 300;
                    _ = Task.Delay(TimeSpan.FromSeconds(delaySec)).ContinueWith(_ => Dispatcher.BeginInvoke(async () =>
                    {
                        if (!_cleanedUp) await RunUpdateCheckAsync(isManual: false);
                    }));
                }
            }
        });
    }

    private async Task RunApplyAvailableUpdateAsync()
    {
        if (_updateService is null || _viewModel?.AvailableUpdate is not { } release || _cleanedUp) return;

        var loc = LocalizationService.Current;
        _viewModel.SetUpdateState(release, $"{loc["Update_Downloading"]}: 0%", updating: true);

        var (started, error) = await _updateService.DownloadAndApplyAsync(
            release,
            statusProgress: (phase, pct) =>
            {
                Dispatcher.BeginInvoke(() =>
                {
                    string text = phase switch
                    {
                        "downloading" => $"{loc["Update_Downloading"]} {release.TagName}: {pct ?? 0}%",
                        "verifying" => loc["Update_Verifying"],
                        "applying" => loc["Update_Applying"],
                        _ => string.Empty
                    };
                    _viewModel?.SetUpdateState(release, text, updating: true);
                });
            },
            prepareForRestart: () =>
            {
                Dispatcher.Invoke(() =>
                {
                    _isUpdatingRestart = true;
                    _viewModel?.CreatePreUpdateBackup();
                    _osdWindow?.ShowMessage("⬇", null, $"{loc["Update_Applying"]} ({release.TagName})");
                });
            });

        if (started)
        {
            await Dispatcher.InvokeAsync(ExitApplication);
        }
        else if (!_cleanedUp)
        {
            await Dispatcher.InvokeAsync(() =>
            {
                _isUpdatingRestart = false;
                _viewModel?.SetUpdateState(release, $"{loc["Update_Failed"]}: {error}", updating: false);
            });
        }
    }

    private void StartSecondInstanceListener(CancellationToken token)
    {
        Task.Run(() =>
        {
            while (!token.IsCancellationRequested && _showFlyoutEvent is not null)
            {
                if (_showFlyoutEvent.WaitOne(400))
                {
                    Dispatcher.BeginInvoke(() => _flyoutWindow?.ShowNearTray());
                }
            }
        }, token);
    }

    private void OnGlobalHotkey(HotkeyAction action)
    {
        if (_viewModel is null) return;
        int step = _viewModel.Settings.HotkeyStep;

        switch (action)
        {
            case HotkeyAction.BrightnessUp:
                _viewModel.StepBrightness(+step);
                break;
            case HotkeyAction.BrightnessDown:
                _viewModel.StepBrightness(-step);
                break;
            case HotkeyAction.ContrastUp:
                _viewModel.StepContrast(+step);
                break;
            case HotkeyAction.ContrastDown:
                _viewModel.StepContrast(-step);
                break;
            case HotkeyAction.ToggleNightMode:
                _viewModel.ToggleQuickNightMode(showOsd: true);
                break;
            case HotkeyAction.EmergencyReset:
                _viewModel.ResetAllMonitors(showOsd: true);
                break;
            case HotkeyAction.ToggleFlyout:
                _flyoutWindow?.ToggleNearTray();
                break;
        }
    }

    private void OpenSavePresetDialog()
    {
        if (_viewModel is null || _flyoutWindow is null) return;

        _flyoutWindow.SuppressAutoHide = true;
        try
        {
            var dlg = new SavePresetDialog();
            if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.PresetName))
            {
                _viewModel.SaveCurrentAsPreset(dlg.PresetName);
            }
        }
        finally
        {
            _flyoutWindow.SuppressAutoHide = false;
            if (_flyoutWindow.IsVisible) _flyoutWindow.Activate();
        }
    }

    private void OpenSettingsWindow()
    {
        if (_viewModel is null) return;

        if (_settingsWindow is not null && _settingsWindow.IsLoaded)
        {
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(_viewModel);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void OnDisplayEnvironmentChanged(object? sender, EventArgs e)
    {
        AppLogger.Info("App", "DisplaySettingsChanged detected; refreshing monitors.");
        Dispatcher.BeginInvoke(() =>
        {
            _viewModel?.RefreshMonitors();
            _viewModel?.ReapplyAfterSystemResume();
        });
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
        {
            AppLogger.Info("App", "System resumed from sleep; resyncing displays.");
            Task.Delay(1500).ContinueWith(_ => Dispatcher.BeginInvoke(() =>
            {
                _viewModel?.RefreshMonitors();
                _viewModel?.ReapplyAfterSystemResume();
            }));

            // Also check for updates smoothly after waking from sleep
            if ((DateTime.UtcNow - _lastSuccessfulUpdateCheckUtc) >= TimeSpan.FromMinutes(30))
            {
                _ = Task.Delay(15000).ContinueWith(_ => Dispatcher.BeginInvoke(async () =>
                {
                    if (!_cleanedUp) await RunUpdateCheckAsync(isManual: false);
                }));
            }
        }
    }

    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect)
        {
            AppLogger.Info("App", $"SessionSwitch ({e.Reason}); restoring active display settings.");
            Task.Delay(600).ContinueWith(_ => Dispatcher.BeginInvoke(() =>
            {
                _viewModel?.RefreshMonitors();
                _viewModel?.ReapplyAfterSystemResume();
            }));
        }
    }

    private void KeepAppUiAboveOverlay()
    {
        if (_flyoutWindow is { IsVisible: true })
        {
            _flyoutWindow.Topmost = false;
            _flyoutWindow.Topmost = true;
        }
        if (_settingsWindow is { IsVisible: true })
        {
            _settingsWindow.Topmost = true;
        }
        if (_osdWindow is { IsVisible: true })
        {
            _osdWindow.Topmost = false;
            _osdWindow.Topmost = true;
        }
    }

    private void ExitApplication()
    {
        CleanupAndDispose();
        Shutdown();
    }

    private static void LogCrash(Exception? ex)
    {
        if (ex is null) return;
        try
        {
            string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BrightScreen");
            System.IO.Directory.CreateDirectory(dir);
            System.IO.File.AppendAllText(
                System.IO.Path.Combine(dir, "error.log"),
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\r\n\r\n");
        }
        catch { }
    }

    private void EmergencyCleanup()
    {
        try { _engine?.ResetAllSoftware(); } catch { }
        try { _overlayService?.HideAll(); } catch { }
    }

    private void CleanupAndDispose()
    {
        if (_cleanedUp) return;
        _cleanedUp = true;

        SystemEvents.DisplaySettingsChanged -= OnDisplayEnvironmentChanged;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        NetworkChange.NetworkAvailabilityChanged -= OnNetworkAvailabilityChanged;

        _watchdogTimer?.Stop();
        _periodicUpdateTimer?.Stop();
        _ipcCts?.Cancel();
        _scheduleService?.Dispose();
        _hotkeyService?.Dispose();
        _updateService?.Dispose();
        _trayService?.Dispose();

        // Preserve active display gamma during seamless auto-update restart (zero white flash)
        bool resetSw = !_isUpdatingRestart && (_viewModel?.Settings.ResetSoftwareOnExit ?? true);
        _viewModel?.Dispose();

        if (_engine is not null)
        {
            _engine.RestoreSoftwareOnDispose = resetSw;
            _engine.Dispose();
        }
        _overlayService?.Dispose();

        try { _settingsWindow?.Close(); } catch { }
        try { _osdWindow?.Close(); } catch { }
        try
        {
            if (_flyoutWindow is not null)
            {
                _flyoutWindow.AllowRealClose = true;
                _flyoutWindow.Close();
            }
        }
        catch { }

        _showFlyoutEvent?.Dispose();
        try { _singleInstanceMutex?.ReleaseMutex(); } catch { }
        _singleInstanceMutex?.Dispose();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        CleanupAndDispose();
        base.OnExit(e);
    }
}
