using System.Text.Json;
using System.Text.Json.Serialization;
using BrightScreen.Core.Models;

namespace BrightScreen.Core.Services;

/// <summary>
/// Crash-safe, update-resilient user settings store persisted in %AppData%\BrightScreen\settings.json
/// (completely separate from the application binary directory so updates never erase user settings).
/// Maintains an automatic last-known-good backup mirror + pre-update safety snapshot.
/// </summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        Converters = { new JsonStringEnumConverter() }
    };

    public string SettingsFilePath { get; }
    public string BackupFilePath => SettingsFilePath + ".backup";
    public string PreUpdateSnapshotPath => SettingsFilePath + ".pre-update.bak";

    public SettingsStore(string? customPath = null)
    {
        if (!string.IsNullOrWhiteSpace(customPath))
        {
            SettingsFilePath = customPath;
        }
        else
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            SettingsFilePath = Path.Combine(appData, "BrightScreen", "settings.json");
        }
    }

    public AppSettings Load()
    {
        if (TryLoadFile(SettingsFilePath, out var primary, out var primaryError))
        {
            return primary;
        }

        if (primaryError is not null)
        {
            AppLogger.Warn("SettingsStore", $"Corrupt settings file detected; attempting backup recovery: {primaryError.Message}");
            try
            {
                if (File.Exists(SettingsFilePath))
                {
                    File.Copy(SettingsFilePath, SettingsFilePath + ".corrupt.bak", overwrite: true);
                }
            }
            catch { }
        }

        // Recover seamlessly from last-known-good backup or pre-update snapshot before falling back to defaults
        if (TryLoadFile(BackupFilePath, out var backup, out _))
        {
            AppLogger.Info("SettingsStore", "Recovered user settings from backup mirror.");
            Save(backup);
            return backup;
        }

        if (TryLoadFile(PreUpdateSnapshotPath, out var snapshot, out _))
        {
            AppLogger.Info("SettingsStore", "Recovered user settings from pre-update safety snapshot.");
            Save(snapshot);
            return snapshot;
        }

        return new AppSettings();
    }

    public void Save(AppSettings settings)
    {
        try
        {
            Normalize(settings);
            string? dir = Path.GetDirectoryName(SettingsFilePath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string json = JsonSerializer.Serialize(settings, JsonOptions);

            // Atomic write to primary file
            string tempPath = SettingsFilePath + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, SettingsFilePath, overwrite: true);

            // Mirror last-known-good copy so sudden power loss or interrupted updates never lose settings
            try
            {
                string bakTmp = BackupFilePath + ".tmp";
                File.WriteAllText(bakTmp, json);
                File.Move(bakTmp, BackupFilePath, overwrite: true);
            }
            catch { }
        }
        catch
        {
            // Never crash UI on transient filesystem locks
        }
    }

    public void CreatePreUpdateSnapshot(AppSettings settings)
    {
        Save(settings);
        try
        {
            if (File.Exists(SettingsFilePath))
            {
                File.Copy(SettingsFilePath, PreUpdateSnapshotPath, overwrite: true);
            }
        }
        catch (Exception ex)
        {
            AppLogger.Warn("SettingsStore", $"Could not create pre-update snapshot: {ex.Message}");
        }
    }

    private static bool TryLoadFile(string path, out AppSettings settings, out Exception? error)
    {
        settings = new AppSettings();
        error = null;
        if (!File.Exists(path)) return false;

        try
        {
            string json = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(json)) return false;
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            if (loaded is null) return false;
            Normalize(loaded);
            settings = loaded;
            return true;
        }
        catch (Exception ex)
        {
            error = ex;
            return false;
        }
    }

    private static void Normalize(AppSettings s)
    {
        if (s.SettingsSchemaVersion < 1) s.SettingsSchemaVersion = 1;
        s.Language = s.Language is "uz" or "en" or "ru" ? s.Language : "uz";
        s.HotkeyStep = System.Math.Clamp(s.HotkeyStep, 1, 25);
        if (!HotkeyFormatting.IsValidBinding(s.ResetHotkeyModifiers, s.ResetHotkeyVirtualKey))
        {
            s.ResetHotkeyModifiers = HotkeyFormatting.DefaultResetModifiers;
            s.ResetHotkeyVirtualKey = HotkeyFormatting.DefaultResetVirtualKey;
        }
        s.DayStartHour = System.Math.Clamp(s.DayStartHour, 0, 23);
        s.DayStartMinute = System.Math.Clamp(s.DayStartMinute, 0, 59);
        s.NightStartHour = System.Math.Clamp(s.NightStartHour, 0, 23);
        s.NightStartMinute = System.Math.Clamp(s.NightStartMinute, 0, 59);
        s.ScheduleTransitionMinutes = System.Math.Clamp(s.ScheduleTransitionMinutes, 0, 180);
        s.DayBrightness = System.Math.Clamp(s.DayBrightness, 0, (int)MonitorAdjustment.MaxBrightness);
        s.DayContrast = System.Math.Clamp(s.DayContrast, 0, 100);
        s.DayColorTemperatureK = System.Math.Clamp(s.DayColorTemperatureK, (int)MonitorAdjustment.MinColorTempK, (int)MonitorAdjustment.MaxColorTempK);
        s.NightBrightness = System.Math.Clamp(s.NightBrightness, 0, (int)MonitorAdjustment.MaxBrightness);
        s.NightContrast = System.Math.Clamp(s.NightContrast, 0, 100);
        s.NightColorTemperatureK = System.Math.Clamp(s.NightColorTemperatureK, (int)MonitorAdjustment.MinColorTempK, (int)MonitorAdjustment.MaxColorTempK);
        s.CustomPresets ??= new();
        s.SavedMonitorAdjustments ??= new();
        s.MonitorControlOverrides ??= new();
        foreach (var adj in s.SavedMonitorAdjustments.Values)
        {
            adj.Clamp();
        }
    }
}
