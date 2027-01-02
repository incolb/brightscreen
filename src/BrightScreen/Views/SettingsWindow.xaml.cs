using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using BrightScreen.Core.Models;
using BrightScreen.Core.Services;
using BrightScreen.ViewModels;

namespace BrightScreen.Views;

public partial class SettingsWindow : Window
{
    private readonly MainViewModel _viewModel;
    private bool _loading = true;
    private bool _isRecordingResetHotkey;

    public SettingsWindow(MainViewModel viewModel)
    {
        _loading = true;
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;

        LocalizationService.Current.LanguageChanged += RefreshComboLabels;
        Closed += (_, _) => LocalizationService.Current.LanguageChanged -= RefreshComboLabels;

        LoadFromSettings();

        Loaded += (_, _) =>
        {
            var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
            BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        };
    }

    private void LoadFromSettings()
    {
        _loading = true;
        try
        {
            var s = _viewModel.Settings;
            RefreshComboLabels();

            SelectComboByTag(UiStyleCombo, s.UiStyle.ToString());
            SelectComboByTag(ThemeModeCombo, s.ThemeMode.ToString());
            SelectComboByTag(LanguageCombo, s.Language);
            SelectComboByTag(ControlModeCombo, s.ControlMode.ToString());

            ShowInTaskbarCheck.IsChecked = s.ShowInTaskbar;
            AutoStartCheck.IsChecked = s.StartWithWindows;
            ResetOnExitCheck.IsChecked = s.ResetSoftwareOnExit;
            ShowOsdCheck.IsChecked = s.ShowOsdOnHotkey;
            AutoUpdateCheck.IsChecked = s.AutoUpdateEnabled;
            HotkeysEnabledCheck.IsChecked = s.HotkeysEnabled;

            HotkeyStepSlider.Value = s.HotkeyStep;
            HotkeyStepLabel.Text = $"{s.HotkeyStep}%";

            ScheduleEnabledCheck.IsChecked = s.ScheduleEnabled;
            DayStartBox.Text = $"{s.DayStartHour:00}:{s.DayStartMinute:00}";
            NightStartBox.Text = $"{s.NightStartHour:00}:{s.NightStartMinute:00}";
            TransitionBox.Text = s.ScheduleTransitionMinutes.ToString();
            DayBrightBox.Text = s.DayBrightness.ToString();
            DayTempBox.Text = s.DayColorTemperatureK.ToString();
            NightBrightBox.Text = s.NightBrightness.ToString();
            NightTempBox.Text = s.NightColorTemperatureK.ToString();

            DiagnosticsList.ItemsSource = _viewModel.Monitors.Select(m => m.Info).ToList();
        }
        finally
        {
            _loading = false;
        }
    }

    private void RefreshComboLabels()
    {
        if (ModeAutoItem is null) return;
        var loc = LocalizationService.Current;
        StyleDefaultItem.Content = loc["Style_Default"];
        StyleMonoGlassItem.Content = loc["Style_MonochromeGlass"];
        ThemeDarkItem.Content = loc["Theme_Dark"];
        ThemeLightItem.Content = loc["Theme_Light"];
        ModeAutoItem.Content = loc["Mode_Auto"];
        ModeHybridBothItem.Content = loc["Mode_HybridBoth"];
        ModeHwItem.Content = loc["Mode_Hardware"];
        ModeSwItem.Content = loc["Mode_Software"];
        if (!_isRecordingResetHotkey && RecordResetHotkeyBtn is not null)
        {
            RecordResetHotkeyBtn.Content = loc["Hotkey_RecordBtn"];
        }
    }

    private static void SelectComboByTag(System.Windows.Controls.ComboBox combo, string tag)
    {
        foreach (ComboBoxItem item in combo.Items)
        {
            if (string.Equals(item.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = item;
                return;
            }
        }
        if (combo.Items.Count > 0) combo.SelectedIndex = 0;
    }

    private void SettingChanged(object sender, RoutedEventArgs e)
    {
        if (_loading || !IsLoaded) return;
        CommitSettings();
    }

    private void SliderSettingChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || HotkeyStepLabel is null) return;
        HotkeyStepLabel.Text = $"{(int)HotkeyStepSlider.Value}%";
        CommitSettings();
    }

    private void TextSettingLostFocus(object sender, RoutedEventArgs e)
    {
        if (_loading || !IsLoaded) return;
        CommitSettings();
    }

    private void CommitSettings()
    {
        var s = _viewModel.Settings;

        if (UiStyleCombo.SelectedItem is ComboBoxItem styleItem
            && styleItem.Tag is string styleStr
            && Enum.TryParse<UiStyle>(styleStr, out var parsedStyle))
        {
            s.UiStyle = parsedStyle;
        }

        if (ThemeModeCombo.SelectedItem is ComboBoxItem themeItem
            && themeItem.Tag is string themeStr
            && Enum.TryParse<ThemeMode>(themeStr, out var parsedTheme))
        {
            s.ThemeMode = parsedTheme;
        }

        if (LanguageCombo.SelectedItem is ComboBoxItem langItem && langItem.Tag is string lang)
        {
            s.Language = lang;
        }

        if (ControlModeCombo.SelectedItem is ComboBoxItem modeItem
            && modeItem.Tag is string modeStr
            && Enum.TryParse<ControlMode>(modeStr, out var parsedMode))
        {
            s.ControlMode = parsedMode;
        }

        s.ShowInTaskbar = ShowInTaskbarCheck.IsChecked == true;
        s.StartWithWindows = AutoStartCheck.IsChecked == true;
        s.ResetSoftwareOnExit = ResetOnExitCheck.IsChecked == true;
        s.ShowOsdOnHotkey = ShowOsdCheck.IsChecked == true;
        s.AutoUpdateEnabled = AutoUpdateCheck.IsChecked == true;
        s.HotkeysEnabled = HotkeysEnabledCheck.IsChecked == true;
        s.HotkeyStep = (int)System.Math.Round(HotkeyStepSlider.Value);
        s.ScheduleEnabled = ScheduleEnabledCheck.IsChecked == true;

        if (TryParseHourMinute(DayStartBox.Text, out int dh, out int dm))
        {
            s.DayStartHour = dh;
            s.DayStartMinute = dm;
        }
        if (TryParseHourMinute(NightStartBox.Text, out int nh, out int nm))
        {
            s.NightStartHour = nh;
            s.NightStartMinute = nm;
        }
        if (int.TryParse(TransitionBox.Text, out int trans))
        {
            s.ScheduleTransitionMinutes = System.Math.Clamp(trans, 0, 180);
        }
        if (int.TryParse(DayBrightBox.Text, out int db))
        {
            s.DayBrightness = System.Math.Clamp(db, 0, (int)MonitorAdjustment.MaxBrightness);
        }
        if (int.TryParse(DayTempBox.Text, out int dt))
        {
            s.DayColorTemperatureK = System.Math.Clamp(dt, (int)MonitorAdjustment.MinColorTempK, (int)MonitorAdjustment.MaxColorTempK);
        }
        if (int.TryParse(NightBrightBox.Text, out int nb))
        {
            s.NightBrightness = System.Math.Clamp(nb, 0, (int)MonitorAdjustment.MaxBrightness);
        }
        if (int.TryParse(NightTempBox.Text, out int nt))
        {
            s.NightColorTemperatureK = System.Math.Clamp(nt, (int)MonitorAdjustment.MinColorTempK, (int)MonitorAdjustment.MaxColorTempK);
        }

        _viewModel.ApplySettingsChanges();
    }

    private static bool TryParseHourMinute(string text, out int hour, out int minute)
    {
        hour = 0;
        minute = 0;
        var parts = text.Trim().Split(':');
        if (parts.Length != 2) return false;
        if (!int.TryParse(parts[0], out hour) || !int.TryParse(parts[1], out minute)) return false;
        return hour is >= 0 and <= 23 && minute is >= 0 and <= 59;
    }

    private void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
        {
            DragMove();
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        StopRecordingResetHotkey();
        CommitSettings();
        Close();
    }

    private void RecordResetHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (_isRecordingResetHotkey)
        {
            StopRecordingResetHotkey();
            return;
        }

        _isRecordingResetHotkey = true;
        HotkeyStatusText.Visibility = Visibility.Collapsed;
        ResetHotkeyBadgeText.Text = LocalizationService.Current["Hotkey_PressPrompt"];
        ResetHotkeyBadgeBorder.BorderBrush = (System.Windows.Media.Brush)FindResource("AccentCyanBrush");
        RecordResetHotkeyBtn.Content = "Esc";
        Keyboard.Focus(this);
    }

    private void DefaultResetHotkey_Click(object sender, RoutedEventArgs e)
    {
        StopRecordingResetHotkey();
        bool ok = _viewModel.ResetHotkeyToDefault();
        ShowHotkeyStatus(ok);
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (!_isRecordingResetHotkey) return;

        e.Handled = true;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (key == Key.Escape)
        {
            StopRecordingResetHotkey();
            return;
        }

        // Wait until user presses a non-modifier primary key alongside Ctrl/Alt/Shift/Win
        if (key is Key.LeftCtrl or Key.RightCtrl
            or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin
            or Key.None or Key.DeadCharProcessed or Key.ImeProcessed)
        {
            return;
        }

        uint mods = 0;
        var km = Keyboard.Modifiers;
        if ((km & ModifierKeys.Control) != 0) mods |= HotkeyFormatting.ModControl;
        if ((km & ModifierKeys.Alt) != 0) mods |= HotkeyFormatting.ModAlt;
        if ((km & ModifierKeys.Shift) != 0) mods |= HotkeyFormatting.ModShift;
        if ((km & ModifierKeys.Windows) != 0) mods |= HotkeyFormatting.ModWin;

        uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
        if (!HotkeyFormatting.IsValidBinding(mods, vk))
        {
            // Require at least one modifier key (e.g. Ctrl/Alt/Shift/Win + Key)
            ResetHotkeyBadgeText.Text = LocalizationService.Current["Hotkey_PressPrompt"];
            return;
        }

        bool saved = _viewModel.TrySetResetHotkey(mods, vk);
        StopRecordingResetHotkey();
        ShowHotkeyStatus(saved);
    }

    private void Window_Deactivated(object? sender, EventArgs e)
    {
        if (_isRecordingResetHotkey)
        {
            StopRecordingResetHotkey();
        }
    }

    private void StopRecordingResetHotkey()
    {
        _isRecordingResetHotkey = false;
        if (ResetHotkeyBadgeText is not null)
        {
            ResetHotkeyBadgeText.Text = _viewModel.ResetHotkeyDisplay;
        }
        if (ResetHotkeyBadgeBorder is not null)
        {
            ResetHotkeyBadgeBorder.SetResourceReference(Border.BorderBrushProperty, "HotkeyChipBorderBrush");
        }
        if (RecordResetHotkeyBtn is not null)
        {
            RecordResetHotkeyBtn.Content = LocalizationService.Current["Hotkey_RecordBtn"];
        }
    }

    private void ShowHotkeyStatus(bool success)
    {
        if (HotkeyStatusText is null) return;
        HotkeyStatusText.Text = LocalizationService.Current[success ? "Hotkey_Saved" : "Hotkey_Conflict"];
        HotkeyStatusText.SetResourceReference(
            TextBlock.ForegroundProperty,
            success ? "AccentGreenBrush" : "AccentRedBrush");
        HotkeyStatusText.Visibility = Visibility.Visible;
    }
}
