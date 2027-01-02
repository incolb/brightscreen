using System.Collections.ObjectModel;
using System.Windows.Threading;
using BrightScreen.Core.Models;
using BrightScreen.Core.Native;
using BrightScreen.Core.Services;
using BrightScreen.Services;

namespace BrightScreen.ViewModels;

public sealed class PresetItemViewModel : ObservableObject
{
    private bool _isActive;

    public ColorPreset Preset { get; }
    public string Id => Preset.Id;
    public string Icon => Preset.Icon;
    public bool CanDelete => !Preset.IsBuiltIn;

    public string DisplayName => !string.IsNullOrEmpty(Preset.LocalizationKey)
        ? LocalizationService.Current[Preset.LocalizationKey]
        : Preset.Name;

    public bool IsActive
    {
        get => _isActive;
        set => SetProperty(ref _isActive, value);
    }

    public PresetItemViewModel(ColorPreset preset)
    {
        Preset = preset;
    }

    public void RefreshName() => OnPropertyChanged(nameof(DisplayName));
}

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly DisplayEngine _engine;
    private readonly SettingsStore _settingsStore;
    private readonly DisplayTransitionAnimator _animator = new();
    private readonly DispatcherTimer _saveDebounceTimer;
    private readonly bool _isPostUpdateLaunch;

    private MonitorViewModel? _selectedMonitor;
    private bool _isPinned;
    private bool _isDrawerExpanded;
    private bool _isApplyingBatch;
    private bool _isNightQuickActive;
    private MonitorAdjustment? _preNightSnapshot;
    private UpdateReleaseInfo? _availableUpdate;
    private bool _isCheckingUpdate;
    private bool _isUpdating;
    private string _updateStatusText = string.Empty;

    public AppSettings Settings { get; }
    public ObservableCollection<MonitorViewModel> Monitors { get; } = new();
    public ObservableCollection<PresetItemViewModel> Presets { get; } = new();

    public event Action? PresetsOrLanguageChanged;
    public event Action? ThemeChangedVisual;
    public event Action<AppIconVariant>? AppIconChanged;
    public event Action<string, int?, string>? OsdRequested;
    public event Action? SettingsOpenRequested;
    public event Action? SavePresetDialogRequested;
    public event Action? MinimizeToTrayRequested;
    public event Action? ManualAdjustmentMade;
    public event Action<bool>? ScheduleChanged;
    public event Action<bool>? HotkeysEnabledChanged;

    public LocalizationService Loc => LocalizationService.Current;

    public MonitorViewModel? SelectedMonitor
    {
        get => _selectedMonitor;
        set
        {
            if (SetProperty(ref _selectedMonitor, value))
            {
                foreach (var m in Monitors)
                {
                    m.IsSelected = ReferenceEquals(m, value);
                }
                OnPropertyChanged(nameof(HasSelectedMonitor));
                OnPropertyChanged(nameof(HasMultipleMonitors));
                OnPropertyChanged(nameof(IsOptimizedActive));
            }
        }
    }

    public bool HasSelectedMonitor => SelectedMonitor is not null;
    public bool HasMultipleMonitors => Monitors.Count > 1;
    public bool IsOptimizedActive => string.Equals(Settings.ActivePresetId, PresetLibrary.PresetOptimized, StringComparison.OrdinalIgnoreCase);

    public bool ShowInTaskbar
    {
        get => Settings.ShowInTaskbar;
        set
        {
            if (Settings.ShowInTaskbar != value)
            {
                Settings.ShowInTaskbar = value;
                OnPropertyChanged();
                ScheduleSave();
            }
        }
    }

    public bool IsDarkTheme => Settings.ThemeMode == ThemeMode.Dark;
    public bool IsMonochromeGlass => Settings.UiStyle == UiStyle.MonochromeGlass;
    public string ThemeModeGlyph => IsDarkTheme ? "☀" : "☾";
    public string UiStyleGlyph => IsMonochromeGlass ? "◈" : "◇";

    public AppIconVariant AppIcon => Settings.AppIcon;
    public bool IsWarmSunIcon => Settings.AppIcon == AppIconVariant.WarmSun;
    public bool IsMonoGlassIcon => Settings.AppIcon == AppIconVariant.MonochromeGlass;
    public System.Windows.Media.ImageSource CurrentAppIcon => AppIconService.GetWpfImageSource(Settings.AppIcon);

    public string ResetHotkeyDisplay => HotkeyFormatting.Format(Settings.ResetHotkeyModifiers, Settings.ResetHotkeyVirtualKey);
    public Func<uint, uint, bool>? ResetHotkeyRegistrar { get; set; }

    public string CurrentVersionText => AutoUpdateService.CurrentVersionDisplay;

    public UpdateReleaseInfo? AvailableUpdate
    {
        get => _availableUpdate;
        private set
        {
            if (SetProperty(ref _availableUpdate, value))
            {
                OnPropertyChanged(nameof(HasAvailableUpdate));
                OnPropertyChanged(nameof(UpdateBannerText));
            }
        }
    }

    public bool HasAvailableUpdate => _availableUpdate is not null;

    public bool IsCheckingUpdate
    {
        get => _isCheckingUpdate;
        private set => SetProperty(ref _isCheckingUpdate, value);
    }

    public bool IsUpdating
    {
        get => _isUpdating;
        private set
        {
            if (SetProperty(ref _isUpdating, value))
            {
                OnPropertyChanged(nameof(UpdateBannerText));
            }
        }
    }

    public string UpdateStatusText
    {
        get => _updateStatusText;
        private set => SetProperty(ref _updateStatusText, value);
    }

    public string UpdateBannerText => _isUpdating
        ? _updateStatusText
        : (_availableUpdate is not null ? $"{Loc["Update_Available"]}: {_availableUpdate.TagName}" : string.Empty);

    public Func<bool, Task>? CheckForUpdatesHandler { get; set; }
    public Func<Task>? ApplyUpdateHandler { get; set; }

    public bool SyncAllMonitors
    {
        get => Settings.SyncAllMonitors;
        set
        {
            if (Settings.SyncAllMonitors != value)
            {
                Settings.SyncAllMonitors = value;
                OnPropertyChanged();
                if (value && SelectedMonitor is not null)
                {
                    TransitionAllMonitorsTo(SelectedMonitor.ToAdjustment(), durationMs: 220);
                }
                ScheduleSave();
            }
        }
    }

    public bool IsPinned
    {
        get => _isPinned;
        set => SetProperty(ref _isPinned, value);
    }

    public bool IsDrawerExpanded
    {
        get => _isDrawerExpanded;
        set => SetProperty(ref _isDrawerExpanded, value);
    }

    public bool IsNightQuickActive
    {
        get => _isNightQuickActive;
        private set => SetProperty(ref _isNightQuickActive, value);
    }

    public bool ScheduleEnabled
    {
        get => Settings.ScheduleEnabled;
        set
        {
            if (Settings.ScheduleEnabled != value)
            {
                Settings.ScheduleEnabled = value;
                OnPropertyChanged();
                ScheduleChanged?.Invoke(value);
                ScheduleSave();
            }
        }
    }

    // Commands
    public RelayCommand SelectMonitorCommand { get; }
    public RelayCommand CycleMonitorModeCommand { get; }
    public RelayCommand ApplyPresetCommand { get; }
    public RelayCommand ApplyOptimizedCommand { get; }
    public RelayCommand DeletePresetCommand { get; }
    public RelayCommand RequestSavePresetCommand { get; }
    public RelayCommand ResetSelectedCommand { get; }
    public RelayCommand ResetParameterCommand { get; }
    public RelayCommand RefreshMonitorsCommand { get; }
    public RelayCommand ToggleNightModeCommand { get; }
    public RelayCommand ToggleThemeModeCommand { get; }
    public RelayCommand ToggleUiStyleCommand { get; }
    public RelayCommand SelectAppIconCommand { get; }
    public RelayCommand TogglePinCommand { get; }
    public RelayCommand ToggleDrawerCommand { get; }
    public RelayCommand MinimizeToTrayCommand { get; }
    public RelayCommand OpenSettingsCommand { get; }
    public RelayCommand SetFilterModeCommand { get; }
    public RelayCommand CheckForUpdatesCommand { get; }
    public RelayCommand ApplyUpdateCommand { get; }

    public MainViewModel(DisplayEngine engine, SettingsStore settingsStore, AppSettings settings, bool isPostUpdateLaunch = false)
    {
        _engine = engine;
        _settingsStore = settingsStore;
        Settings = settings;
        _isPostUpdateLaunch = isPostUpdateLaunch;

        LocalizationService.Current.Language = settings.Language;
        LocalizationService.Current.LanguageChanged += OnLanguageChanged;

        _saveDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        _saveDebounceTimer.Tick += (_, _) =>
        {
            _saveDebounceTimer.Stop();
            SaveSettingsNow();
        };

        SelectMonitorCommand = new RelayCommand(p =>
        {
            if (p is MonitorViewModel vm) SelectedMonitor = vm;
        });
        CycleMonitorModeCommand = new RelayCommand(p =>
        {
            if (p is MonitorViewModel vm) CycleMonitorControlMode(vm);
        });
        ApplyPresetCommand = new RelayCommand(p =>
        {
            if (p is string id) ApplyPresetById(id, showOsd: false);
            else if (p is PresetItemViewModel pvm) ApplyPresetById(pvm.Id, showOsd: false);
        });
        ApplyOptimizedCommand = new RelayCommand(() => ApplyPresetById(PresetLibrary.PresetOptimized, showOsd: false));
        DeletePresetCommand = new RelayCommand(p =>
        {
            if (p is string id) DeleteCustomPreset(id);
            else if (p is PresetItemViewModel pvm) DeleteCustomPreset(pvm.Id);
        });
        RequestSavePresetCommand = new RelayCommand(() => SavePresetDialogRequested?.Invoke());
        ResetSelectedCommand = new RelayCommand(() => ResetCurrentSelection(showOsd: false));
        ResetParameterCommand = new RelayCommand(p =>
        {
            if (p is string paramName) ResetSingleParameter(paramName);
        });
        RefreshMonitorsCommand = new RelayCommand(RefreshMonitors);
        ToggleNightModeCommand = new RelayCommand(() => ToggleQuickNightMode(showOsd: false));
        ToggleThemeModeCommand = new RelayCommand(ToggleThemeMode);
        ToggleUiStyleCommand = new RelayCommand(ToggleUiStyle);
        SelectAppIconCommand = new RelayCommand(p =>
        {
            if (p is AppIconVariant v) SetAppIcon(v);
            else if (p is string s && Enum.TryParse<AppIconVariant>(s, out var parsed)) SetAppIcon(parsed);
        });
        TogglePinCommand = new RelayCommand(() => IsPinned = !IsPinned);
        ToggleDrawerCommand = new RelayCommand(() => IsDrawerExpanded = !IsDrawerExpanded);
        MinimizeToTrayCommand = new RelayCommand(() => MinimizeToTrayRequested?.Invoke());
        OpenSettingsCommand = new RelayCommand(() => SettingsOpenRequested?.Invoke());
        CheckForUpdatesCommand = new RelayCommand(() =>
        {
            if (CheckForUpdatesHandler is not null && !IsCheckingUpdate && !IsUpdating)
            {
                _ = CheckForUpdatesHandler(true);
            }
        });
        ApplyUpdateCommand = new RelayCommand(() =>
        {
            if (ApplyUpdateHandler is not null && AvailableUpdate is not null && !IsUpdating)
            {
                _ = ApplyUpdateHandler();
            }
        });
        SetFilterModeCommand = new RelayCommand(p =>
        {
            if (SelectedMonitor is null) return;
            if (p is ColorFilterMode mode)
            {
                SelectedMonitor.FilterMode = mode;
            }
            else if (p is string name && Enum.TryParse<ColorFilterMode>(name, out var parsed))
            {
                SelectedMonitor.FilterMode = parsed;
            }
        });

        RebuildPresets();
        RefreshMonitors(restoreSavedAdjustments: true);
    }

    public void SetUpdateState(UpdateReleaseInfo? release, string statusText, bool checking = false, bool updating = false)
    {
        AvailableUpdate = release;
        IsCheckingUpdate = checking;
        IsUpdating = updating;
        UpdateStatusText = statusText;
        OnPropertyChanged(nameof(UpdateBannerText));
    }

    public void CreatePreUpdateBackup()
    {
        _settingsStore.CreatePreUpdateSnapshot(Settings);
    }

    public void ToggleThemeMode()
    {
        Settings.ThemeMode = Settings.ThemeMode == ThemeMode.Dark ? ThemeMode.Light : ThemeMode.Dark;
        ApplyThemeLive();
        ScheduleSave();
    }

    public void ToggleUiStyle()
    {
        Settings.UiStyle = Settings.UiStyle == UiStyle.Default ? UiStyle.MonochromeGlass : UiStyle.Default;
        ApplyThemeLive();
        ScheduleSave();
    }

    public void SetAppIcon(AppIconVariant variant)
    {
        if (Settings.AppIcon == variant) return;
        Settings.AppIcon = variant;
        ApplyAppIconLive();
        ScheduleSave();
    }

    public void ApplyAppIconLive()
    {
        AppIconService.ApplyToAllWindows(Settings.AppIcon);
        AppIconService.SyncWindowsShortcutsAsync(Settings.AppIcon);
        OnPropertyChanged(nameof(AppIcon));
        OnPropertyChanged(nameof(IsWarmSunIcon));
        OnPropertyChanged(nameof(IsMonoGlassIcon));
        OnPropertyChanged(nameof(CurrentAppIcon));
        AppIconChanged?.Invoke(Settings.AppIcon);
    }

    public void ApplyThemeLive()
    {
        ThemeManager.ApplyTheme(Settings.UiStyle, Settings.ThemeMode);
        OnPropertyChanged(nameof(IsDarkTheme));
        OnPropertyChanged(nameof(IsMonochromeGlass));
        OnPropertyChanged(nameof(ThemeModeGlyph));
        OnPropertyChanged(nameof(UiStyleGlyph));
        ThemeChangedVisual?.Invoke();
    }

    public bool TrySetResetHotkey(uint modifiers, uint virtualKey)
    {
        if (!HotkeyFormatting.IsValidBinding(modifiers, virtualKey))
        {
            return false;
        }

        if (ResetHotkeyRegistrar is not null && !ResetHotkeyRegistrar(modifiers, virtualKey))
        {
            return false;
        }

        Settings.ResetHotkeyModifiers = modifiers;
        Settings.ResetHotkeyVirtualKey = virtualKey;
        OnPropertyChanged(nameof(ResetHotkeyDisplay));
        SaveSettingsNow();
        return true;
    }

    public bool ResetHotkeyToDefault()
    {
        return TrySetResetHotkey(HotkeyFormatting.DefaultResetModifiers, HotkeyFormatting.DefaultResetVirtualKey);
    }

    public MonitorControlOverride GetMonitorOverride(string monitorId)
    {
        return Settings.MonitorControlOverrides.TryGetValue(monitorId, out var ov)
            ? ov
            : MonitorControlOverride.Auto;
    }

    public void RefreshMonitors() => RefreshMonitors(restoreSavedAdjustments: false);

    public void RefreshMonitors(bool restoreSavedAdjustments)
    {
        _animator.CancelAll();
        string? prevSelectedId = SelectedMonitor?.Id;
        var infos = _engine.RefreshMonitors(Settings.ControlMode, Settings.MonitorControlOverrides, probeHardwareSynchronously: false);

        Monitors.Clear();
        foreach (var info in infos)
        {
            var ov = GetMonitorOverride(info.Id);
            MonitorAdjustment adj;
            if (restoreSavedAdjustments && Settings.SavedMonitorAdjustments.TryGetValue(info.Id, out var saved))
            {
                adj = saved.Clone();
                adj.Clamp();
                // Safety floor on fresh cold boot so users never accidentally boot into 0% pitch black
                if (!_isPostUpdateLaunch && adj.Brightness < 12.0)
                {
                    adj.Brightness = 15.0;
                }
                _engine.ApplyAdjustment(info.Id, adj, Settings.ControlMode, ov);
            }
            else
            {
                adj = _engine.GetAdjustment(info.Id);
            }

            string badge = DisplayEngine.GetEffectiveBadge(info, Settings.ControlMode, ov);
            var vm = new MonitorViewModel(info, adj, badge, OnMonitorAdjusted);
            Monitors.Add(vm);
        }

        SelectedMonitor = Monitors.FirstOrDefault(m => string.Equals(m.Id, prevSelectedId, StringComparison.OrdinalIgnoreCase))
            ?? Monitors.FirstOrDefault();

        OnPropertyChanged(nameof(HasSelectedMonitor));
        OnPropertyChanged(nameof(HasMultipleMonitors));

        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        _ = Task.Run(() =>
        {
            try
            {
                _engine.ProbeHardwareForCurrentMonitors(Settings.ControlMode, Settings.MonitorControlOverrides);
                dispatcher?.BeginInvoke(() =>
                {
                    foreach (var vm in Monitors)
                    {
                        var ov = GetMonitorOverride(vm.Id);
                        vm.ControlBadge = DisplayEngine.GetEffectiveBadge(vm.Info, Settings.ControlMode, ov);
                        if (Settings.SavedMonitorAdjustments.ContainsKey(vm.Id))
                        {
                            // Re-apply user's preserved adjustment now that hardware capabilities are known
                            _engine.ApplyAdjustment(vm.Id, vm.ToAdjustment(), Settings.ControlMode, ov);
                            continue;
                        }
                        var updated = _engine.GetAdjustment(vm.Id);
                        if (System.Math.Abs(vm.Brightness - 100.0) < 0.1
                            && System.Math.Abs(vm.Contrast - 50.0) < 0.1
                            && (System.Math.Abs(updated.Brightness - 100.0) > 0.1 || System.Math.Abs(updated.Contrast - 50.0) > 0.1))
                        {
                            vm.LoadFromAdjustment(updated);
                        }
                    }
                });
            }
            catch (Exception ex)
            {
                AppLogger.Error("MainViewModel", "Background hardware probe failed", ex);
            }
        });
    }

    public void ReapplyAfterSystemResume()
    {
        _engine.ReapplyAllActive(Settings.ControlMode, Settings.MonitorControlOverrides);
    }

    private void CycleMonitorControlMode(MonitorViewModel vm)
    {
        SelectedMonitor = vm;

        if (!vm.Info.HasAnyHardwareBrightness && !vm.Info.HasAnyHardwareContrast)
        {
            if (Settings.ShowOsdOnHotkey)
            {
                OsdRequested?.Invoke("🖥", null, $"{vm.ShortName}: {vm.ControlBadge}");
            }
            return;
        }

        var current = GetMonitorOverride(vm.Id);
        MonitorControlOverride next = current switch
        {
            MonitorControlOverride.Auto => MonitorControlOverride.HybridBoth,
            MonitorControlOverride.HybridBoth => MonitorControlOverride.Hardware,
            MonitorControlOverride.Hardware => MonitorControlOverride.Software,
            _ => MonitorControlOverride.Auto
        };

        if (next == MonitorControlOverride.Auto)
        {
            Settings.MonitorControlOverrides.Remove(vm.Id);
        }
        else
        {
            Settings.MonitorControlOverrides[vm.Id] = next;
        }

        vm.ControlBadge = DisplayEngine.GetEffectiveBadge(vm.Info, Settings.ControlMode, next);
        _engine.ApplyAdjustment(vm.Id, vm.ToAdjustment(), Settings.ControlMode, next);
        ScheduleSave();

        if (Settings.ShowOsdOnHotkey)
        {
            OsdRequested?.Invoke("⚡", null, $"{vm.ShortName}: {vm.ControlBadge}");
        }
    }

    public void ResetSingleParameter(string paramName)
    {
        if (SelectedMonitor is null) return;
        var target = SelectedMonitor.ToAdjustment();
        switch (paramName)
        {
            case "Brightness": target.Brightness = MonitorAdjustment.NaturalBrightness; break;
            case "Contrast": target.Contrast = 50.0; break;
            case "ColorTemp": target.ColorTemperatureK = MonitorAdjustment.NeutralColorTempK; break;
            case "Saturation": target.Saturation = 100.0; break;
            case "Gamma": target.Gamma = 1.00; break;
            case "Red": target.RedGain = 100.0; break;
            case "Green": target.GreenGain = 100.0; break;
            case "Blue": target.BlueGain = 100.0; break;
            default: return;
        }

        ClearActivePresetMarker();
        ManualAdjustmentMade?.Invoke();
        if (SyncAllMonitors) TransitionAllMonitorsTo(target, durationMs: 200);
        else TransitionMonitorTo(SelectedMonitor, target, durationMs: 200);
        ScheduleSave();
    }

    public void RebuildPresets()
    {
        Presets.Clear();
        foreach (var preset in PresetLibrary.GetAllPresets(Settings.CustomPresets))
        {
            var vm = new PresetItemViewModel(preset)
            {
                IsActive = string.Equals(preset.Id, Settings.ActivePresetId, StringComparison.OrdinalIgnoreCase)
            };
            Presets.Add(vm);
        }
        OnPropertyChanged(nameof(IsOptimizedActive));
        PresetsOrLanguageChanged?.Invoke();
    }

    private void OnMonitorAdjusted(MonitorViewModel source, bool isMatrixProperty)
    {
        if (_isApplyingBatch) return;

        // Manual slider interaction takes immediate priority over any running preset animation
        _animator.Cancel(source.Id);

        var adj = source.ToAdjustment();
        ClearActivePresetMarker();
        ManualAdjustmentMade?.Invoke();

        if (SyncAllMonitors)
        {
            _animator.CancelAll();
            ApplyImmediateToAllMonitors(adj);
        }
        else
        {
            if (isMatrixProperty)
            {
                foreach (var other in Monitors)
                {
                    if (!ReferenceEquals(other, source))
                    {
                        other.SyncMatrixPropertiesSilently(adj.Saturation, adj.FilterMode);
                    }
                }
            }

            _engine.ApplyAdjustment(source.Id, adj, Settings.ControlMode, GetMonitorOverride(source.Id));
            Settings.SavedMonitorAdjustments[source.Id] = adj.Clone();
        }

        ScheduleSave();
    }

    private void ApplyImmediateToAllMonitors(MonitorAdjustment adj)
    {
        _isApplyingBatch = true;
        try
        {
            foreach (var mon in Monitors)
            {
                mon.LoadFromAdjustment(adj);
                _engine.ApplyAdjustment(mon.Id, adj, Settings.ControlMode, GetMonitorOverride(mon.Id));
                Settings.SavedMonitorAdjustments[mon.Id] = adj.Clone();
            }
        }
        finally
        {
            _isApplyingBatch = false;
        }
    }

    private void TransitionMonitorTo(MonitorViewModel monitor, MonitorAdjustment target, double durationMs)
    {
        var start = monitor.ToAdjustment();
        var goal = target.Clone();
        goal.Clamp();

        _animator.StartTransition(
            monitor.Id,
            start,
            goal,
            durationMs,
            frame =>
            {
                _isApplyingBatch = true;
                try
                {
                    monitor.LoadFromAdjustment(frame);
                    foreach (var other in Monitors)
                    {
                        if (!ReferenceEquals(other, monitor))
                        {
                            other.SyncMatrixPropertiesSilently(frame.Saturation, frame.FilterMode);
                        }
                    }
                    _engine.ApplyAdjustment(monitor.Id, frame, Settings.ControlMode, GetMonitorOverride(monitor.Id));
                }
                finally
                {
                    _isApplyingBatch = false;
                }
            },
            onCompleted: () =>
            {
                Settings.SavedMonitorAdjustments[monitor.Id] = goal.Clone();
            });
    }

    private void TransitionAllMonitorsTo(MonitorAdjustment target, double durationMs)
    {
        foreach (var mon in Monitors)
        {
            TransitionMonitorTo(mon, target, durationMs);
        }
    }

    public void ApplyPresetById(string presetId, bool showOsd = true)
    {
        var item = Presets.FirstOrDefault(p => string.Equals(p.Id, presetId, StringComparison.OrdinalIgnoreCase));
        if (item is null) return;

        ManualAdjustmentMade?.Invoke();

        bool isOptimized = string.Equals(item.Id, PresetLibrary.PresetOptimized, StringComparison.OrdinalIgnoreCase);

        Settings.ActivePresetId = item.Id;
        foreach (var p in Presets)
        {
            p.IsActive = string.Equals(p.Id, item.Id, StringComparison.OrdinalIgnoreCase);
        }
        OnPropertyChanged(nameof(IsOptimizedActive));

        IsNightQuickActive = string.Equals(item.Id, PresetLibrary.PresetNight, StringComparison.OrdinalIgnoreCase);

        if (isOptimized)
        {
            if (SyncAllMonitors || SelectedMonitor is null)
            {
                foreach (var mon in Monitors)
                {
                    TransitionMonitorTo(mon, mon.Info.Analysis.OptimizedAdjustment, durationMs: 260);
                }
            }
            else
            {
                TransitionMonitorTo(SelectedMonitor, SelectedMonitor.Info.Analysis.OptimizedAdjustment, durationMs: 260);
            }

            if (showOsd && Settings.ShowOsdOnHotkey)
            {
                int? b = SelectedMonitor is null ? null : (int)System.Math.Round(SelectedMonitor.Info.Analysis.OptimizedAdjustment.Brightness);
                OsdRequested?.Invoke("✦", b, $"{item.DisplayName} ({SelectedMonitor?.ShortName})");
            }

            ScheduleSave();
            return;
        }

        var adj = item.Preset.ToAdjustment();
        if (SyncAllMonitors || SelectedMonitor is null)
        {
            TransitionAllMonitorsTo(adj, durationMs: 260);
        }
        else
        {
            TransitionMonitorTo(SelectedMonitor, adj, durationMs: 260);
        }

        if (showOsd && Settings.ShowOsdOnHotkey)
        {
            OsdRequested?.Invoke(item.Icon, System.Math.Min(100, (int)System.Math.Round(adj.Brightness)), item.DisplayName);
        }

        ScheduleSave();
    }

    public void SaveCurrentAsPreset(string name)
    {
        if (SelectedMonitor is null || string.IsNullOrWhiteSpace(name)) return;

        string id = "custom_" + Guid.NewGuid().ToString("N")[..8];
        var preset = ColorPreset.FromAdjustment(id, name.Trim(), SelectedMonitor.ToAdjustment(), "★");
        Settings.CustomPresets.Add(preset);
        Settings.ActivePresetId = id;
        RebuildPresets();
        SaveSettingsNow();
    }

    public void DeleteCustomPreset(string presetId)
    {
        int removed = Settings.CustomPresets.RemoveAll(p => string.Equals(p.Id, presetId, StringComparison.OrdinalIgnoreCase));
        if (removed > 0)
        {
            if (string.Equals(Settings.ActivePresetId, presetId, StringComparison.OrdinalIgnoreCase))
            {
                Settings.ActivePresetId = string.Empty;
            }
            RebuildPresets();
            SaveSettingsNow();
        }
    }

    public void StepBrightness(int delta)
    {
        if (SelectedMonitor is null) return;
        var target = SelectedMonitor.ToAdjustment();
        target.Brightness = System.Math.Clamp(System.Math.Round(target.Brightness) + delta, MonitorAdjustment.MinBrightness, MonitorAdjustment.MaxBrightness);

        ClearActivePresetMarker();
        ManualAdjustmentMade?.Invoke();
        if (SyncAllMonitors) TransitionAllMonitorsTo(target, durationMs: 130);
        else TransitionMonitorTo(SelectedMonitor, target, durationMs: 130);

        if (Settings.ShowOsdOnHotkey)
        {
            int barPct = (int)System.Math.Round((target.Brightness / MonitorAdjustment.MaxBrightness) * 100.0);
            int disp = (int)System.Math.Round(target.Brightness);
            string tag = disp == 0 ? $"0% · {Loc["BrightnessOffTag"]}" : disp > 100 ? $"{disp}% · {Loc["BrightnessMaxTag"]}" : $"{disp}%";
            OsdRequested?.Invoke("☀", barPct, $"{Loc["Brightness"]}: {tag}");
        }

        ScheduleSave();
    }

    public void StepContrast(int delta)
    {
        if (SelectedMonitor is null) return;
        var target = SelectedMonitor.ToAdjustment();
        target.Contrast = System.Math.Clamp(System.Math.Round(target.Contrast) + delta, 0.0, 100.0);

        ClearActivePresetMarker();
        ManualAdjustmentMade?.Invoke();
        if (SyncAllMonitors) TransitionAllMonitorsTo(target, durationMs: 130);
        else TransitionMonitorTo(SelectedMonitor, target, durationMs: 130);

        if (Settings.ShowOsdOnHotkey)
        {
            int disp = (int)System.Math.Round(target.Contrast);
            OsdRequested?.Invoke("◐", disp, $"{Loc["Contrast"]}: {disp}%");
        }

        ScheduleSave();
    }

    public void ToggleQuickNightMode(bool showOsd = true)
    {
        ManualAdjustmentMade?.Invoke();

        if (!IsNightQuickActive)
        {
            _preNightSnapshot = SelectedMonitor?.ToAdjustment();
            ApplyPresetById(PresetLibrary.PresetNight, showOsd: false);
            IsNightQuickActive = true;
            if (showOsd && Settings.ShowOsdOnHotkey)
            {
                OsdRequested?.Invoke("☾", 35, Loc["Osd_NightOn"]);
            }
        }
        else
        {
            IsNightQuickActive = false;
            if (_preNightSnapshot is not null && SelectedMonitor is not null)
            {
                ClearActivePresetMarker();
                if (SyncAllMonitors) TransitionAllMonitorsTo(_preNightSnapshot, durationMs: 280);
                else TransitionMonitorTo(SelectedMonitor, _preNightSnapshot, durationMs: 280);
            }
            else
            {
                ApplyPresetById(PresetLibrary.PresetStandard, showOsd: false);
            }

            if (showOsd && Settings.ShowOsdOnHotkey)
            {
                OsdRequested?.Invoke("☀", 100, Loc["Osd_NightOff"]);
            }
        }
    }

    public void ResetCurrentSelection(bool showOsd = false)
    {
        ClearActivePresetMarker();
        IsNightQuickActive = false;
        ManualAdjustmentMade?.Invoke();

        if (SyncAllMonitors || SelectedMonitor is null)
        {
            ResetAllMonitors(showOsd);
            return;
        }

        var neutral = BuildNeutralTargetFor(SelectedMonitor);
        TransitionMonitorTo(SelectedMonitor, neutral, durationMs: 170);

        if (showOsd && Settings.ShowOsdOnHotkey)
        {
            OsdRequested?.Invoke("↺", null, Loc["Osd_Reset"]);
        }

        ScheduleSave();
    }

    public void ResetAllMonitors(bool showOsd = true)
    {
        ClearActivePresetMarker();
        IsNightQuickActive = false;
        ManualAdjustmentMade?.Invoke();

        foreach (var mon in Monitors)
        {
            var neutral = BuildNeutralTargetFor(mon);
            TransitionMonitorTo(mon, neutral, durationMs: 160);
        }

        if (showOsd && Settings.ShowOsdOnHotkey)
        {
            OsdRequested?.Invoke("↺", null, Loc["Osd_Reset"]);
        }

        SaveSettingsNow();
    }

    private MonitorAdjustment BuildNeutralTargetFor(MonitorViewModel mon)
    {
        DisplayEngine.ResolveChannels(mon.Info, Settings.ControlMode, GetMonitorOverride(mon.Id),
            out bool useHwB, out bool useSwB, out bool useHwC, out bool useSwC);
        double targetB = (useHwB && !useSwB) ? mon.Info.InitialHardwareBrightness : MonitorAdjustment.NaturalBrightness;
        double targetC = (useHwC && !useSwC) ? mon.Info.InitialHardwareContrast : 50.0;
        return MonitorAdjustment.CreateNeutral(targetB, targetC);
    }

    public void ApplyScheduleSnapshot(ScheduleSnapshot snapshot)
    {
        foreach (var mon in Monitors)
        {
            var adj = mon.ToAdjustment();
            adj.Brightness = snapshot.Brightness;
            adj.Contrast = snapshot.Contrast;
            adj.ColorTemperatureK = snapshot.ColorTemperatureK;
            TransitionMonitorTo(mon, adj, durationMs: 420);
        }
        IsNightQuickActive = snapshot.IsNightActive;
    }

    public void ApplySettingsChanges()
    {
        LocalizationService.Current.Language = Settings.Language;
        ApplyThemeLive();
        OnPropertyChanged(nameof(ShowInTaskbar));
        AutoStartService.SetEnabled(Settings.StartWithWindows);
        HotkeysEnabledChanged?.Invoke(Settings.HotkeysEnabled);
        ScheduleChanged?.Invoke(Settings.ScheduleEnabled);
        OnPropertyChanged(nameof(ScheduleEnabled));

        foreach (var mon in Monitors)
        {
            var ov = GetMonitorOverride(mon.Id);
            mon.ControlBadge = DisplayEngine.GetEffectiveBadge(mon.Info, Settings.ControlMode, ov);
            _engine.ApplyAdjustment(mon.Id, mon.ToAdjustment(), Settings.ControlMode, ov);
        }

        SaveSettingsNow();
    }

    public IEnumerable<ColorPreset> GetAllPresets() => PresetLibrary.GetAllPresets(Settings.CustomPresets);

    private void ClearActivePresetMarker()
    {
        if (!string.IsNullOrEmpty(Settings.ActivePresetId))
        {
            Settings.ActivePresetId = string.Empty;
            foreach (var p in Presets) p.IsActive = false;
            OnPropertyChanged(nameof(IsOptimizedActive));
        }
    }

    private void OnLanguageChanged()
    {
        foreach (var p in Presets) p.RefreshName();
        foreach (var m in Monitors) m.RefreshLocalizedLabels();
        OnPropertyChanged(nameof(Loc));
        PresetsOrLanguageChanged?.Invoke();
    }

    private void ScheduleSave()
    {
        _saveDebounceTimer.Stop();
        _saveDebounceTimer.Start();
    }

    public void SaveSettingsNow()
    {
        _settingsStore.Save(Settings);
    }

    public void Dispose()
    {
        _animator.Dispose();
        _saveDebounceTimer.Stop();
        LocalizationService.Current.LanguageChanged -= OnLanguageChanged;
        SaveSettingsNow();
    }
}
