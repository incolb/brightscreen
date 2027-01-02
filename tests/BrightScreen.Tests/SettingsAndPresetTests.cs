using BrightScreen.Core.Models;
using BrightScreen.Core.Native;
using BrightScreen.Core.Services;
using Xunit;

namespace BrightScreen.Tests;

public sealed class SettingsAndPresetTests
{
    [Fact]
    public void SettingsStore_RoundTripsAllPropertiesAndCustomPresets()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"brightscreen_test_{Guid.NewGuid():N}.json");
        try
        {
            var store = new SettingsStore(tempFile);
            var original = new AppSettings
            {
                Language = "en",
                UiStyle = UiStyle.MonochromeGlass,
                ThemeMode = ThemeMode.Light,
                AppIcon = AppIconVariant.MonochromeGlass,
                ShowInTaskbar = false,
                ControlMode = ControlMode.SoftwareOnly,
                SyncAllMonitors = true,
                HotkeyStep = 8,
                ResetHotkeyModifiers = HotkeyFormatting.ModControl | HotkeyFormatting.ModShift,
                ResetHotkeyVirtualKey = 0x7B, // F12
                ScheduleEnabled = true,
                NightColorTemperatureK = 3100,
                CustomPresets =
                [
                    ColorPreset.FromAdjustment("custom_1", "My Studio", new MonitorAdjustment
                    {
                        Brightness = 122,
                        Contrast = 58,
                        ColorTemperatureK = 5600,
                        Gamma = 1.05,
                        Saturation = 112,
                        FilterMode = ColorFilterMode.Sepia
                    })
                ]
            };

            store.Save(original);
            var loaded = store.Load();

            Assert.Equal("en", loaded.Language);
            Assert.Equal(UiStyle.MonochromeGlass, loaded.UiStyle);
            Assert.Equal(ThemeMode.Light, loaded.ThemeMode);
            Assert.Equal(AppIconVariant.MonochromeGlass, loaded.AppIcon);
            Assert.False(loaded.ShowInTaskbar);
            Assert.Equal(ControlMode.SoftwareOnly, loaded.ControlMode);
            Assert.True(loaded.SyncAllMonitors);
            Assert.Equal(8, loaded.HotkeyStep);
            Assert.Equal(HotkeyFormatting.ModControl | HotkeyFormatting.ModShift, loaded.ResetHotkeyModifiers);
            Assert.Equal(0x7Bu, loaded.ResetHotkeyVirtualKey);
            Assert.True(loaded.ScheduleEnabled);
            Assert.Equal(3100, loaded.NightColorTemperatureK);
            Assert.Single(loaded.CustomPresets);
            Assert.Equal("My Studio", loaded.CustomPresets[0].Name);
            Assert.Equal(122, loaded.CustomPresets[0].Brightness);
            Assert.Equal(ColorFilterMode.Sepia, loaded.CustomPresets[0].FilterMode);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void DdcPercentMapping_RoundTripsNonStandardRanges()
    {
        uint raw = DdcCiBackend.MapPercent(50, 20, 220);
        Assert.Equal(120u, raw);
        Assert.Equal(50, DdcCiBackend.NormalizeToPercent(raw, 20, 220));
    }

    [Fact]
    public void BuiltInPresets_AllClampCleanlyAndHaveUniqueIds()
    {
        var builtIn = PresetLibrary.GetBuiltInPresets();
        Assert.True(builtIn.Count >= 6);
        Assert.Equal(builtIn.Count, builtIn.Select(p => p.Id).Distinct().Count());
        foreach (var preset in builtIn)
        {
            var adj = preset.ToAdjustment();
            Assert.InRange(adj.Brightness, 0, MonitorAdjustment.MaxBrightness);
            Assert.InRange(adj.Contrast, 0, 100);
            Assert.InRange(adj.ColorTemperatureK, 1900, 10000);
            Assert.InRange(adj.Saturation, 0, 150);
        }
    }

    [Fact]
    public void CorruptSettingsFile_BacksUpAndRecoversCleanly()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"brightscreen_corrupt_{Guid.NewGuid():N}.json");
        string bakFile = tempFile + ".corrupt.bak";
        try
        {
            File.WriteAllText(tempFile, "{ broken json !!!");
            var store = new SettingsStore(tempFile);
            var loaded = store.Load();

            Assert.NotNull(loaded);
            Assert.Equal("uz", loaded.Language);
            Assert.True(File.Exists(bakFile));
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
            if (File.Exists(bakFile)) File.Delete(bakFile);
        }
    }

    [Fact]
    public void HotkeyFormatting_ValidatesAndFormatsBindingsAccurately()
    {
        Assert.Equal("Ctrl+Alt+R", HotkeyFormatting.Format(HotkeyFormatting.DefaultResetModifiers, HotkeyFormatting.DefaultResetVirtualKey));
        Assert.Equal("Ctrl+Shift+F12", HotkeyFormatting.Format(HotkeyFormatting.ModControl | HotkeyFormatting.ModShift, 0x7B));
        Assert.Equal("Alt+Home", HotkeyFormatting.Format(HotkeyFormatting.ModAlt, 0x24));
        Assert.Equal("Ctrl+Win+0", HotkeyFormatting.Format(HotkeyFormatting.ModControl | HotkeyFormatting.ModWin, 0x30));

        // Reject missing modifiers, Escape, and standalone modifier keys
        Assert.False(HotkeyFormatting.IsValidBinding(0, 0x52));
        Assert.False(HotkeyFormatting.IsValidBinding(HotkeyFormatting.ModControl, 0x1B)); // Escape
        Assert.False(HotkeyFormatting.IsValidBinding(HotkeyFormatting.ModControl, 0x11)); // Ctrl itself
        Assert.False(HotkeyFormatting.IsValidBinding(HotkeyFormatting.ModAlt, 0x12));     // Alt itself
        Assert.Equal("Ctrl+Alt+R", HotkeyFormatting.Format(0, 0x52));
    }

    [Fact]
    public void SettingsStore_SanitizesInvalidResetHotkeyToDefault()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"brightscreen_badhk_{Guid.NewGuid():N}.json");
        try
        {
            var store = new SettingsStore(tempFile);
            store.Save(new AppSettings
            {
                ResetHotkeyModifiers = 0,
                ResetHotkeyVirtualKey = 0x1B
            });

            var loaded = store.Load();
            Assert.Equal(HotkeyFormatting.DefaultResetModifiers, loaded.ResetHotkeyModifiers);
            Assert.Equal(HotkeyFormatting.DefaultResetVirtualKey, loaded.ResetHotkeyVirtualKey);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void SettingsStore_RecoversFromBackupAndPreUpdateSnapshotWhenPrimaryIsCorrupted()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"brightscreen_rec_{Guid.NewGuid():N}.json");
        var store = new SettingsStore(tempFile);
        try
        {
            var original = new AppSettings
            {
                Language = "ru",
                UiStyle = UiStyle.MonochromeGlass,
                AppIcon = AppIconVariant.MonochromeGlass,
                AutoUpdateEnabled = true,
                HotkeyStep = 7
            };
            store.CreatePreUpdateSnapshot(original);

            // Corrupt primary file (simulating power cut mid-write)
            File.WriteAllText(tempFile, "{ corrupted!");
            var recovered = store.Load();
            Assert.Equal("ru", recovered.Language);
            Assert.Equal(UiStyle.MonochromeGlass, recovered.UiStyle);
            Assert.Equal(AppIconVariant.MonochromeGlass, recovered.AppIcon);
            Assert.Equal(7, recovered.HotkeyStep);

            // Also test fallback to pre-update snapshot if both primary and backup are missing/corrupt
            File.WriteAllText(tempFile, "{ corrupted!");
            if (File.Exists(store.BackupFilePath)) File.Delete(store.BackupFilePath);
            var fromSnapshot = store.Load();
            Assert.Equal("ru", fromSnapshot.Language);
            Assert.Equal(7, fromSnapshot.HotkeyStep);
        }
        finally
        {
            foreach (var p in new[] { tempFile, store.BackupFilePath, store.PreUpdateSnapshotPath, tempFile + ".corrupt.bak" })
            {
                if (File.Exists(p)) File.Delete(p);
            }
        }
    }

    [Fact]
    public void UpdateChecker_ParsesReleaseJsonVersionsAndSha256Accurately()
    {
        Assert.True(UpdateChecker.TryParseSemVer("v0.0.0", out var v000));
        Assert.Equal("v0.0.0", UpdateChecker.FormatVersion(v000));
        Assert.True(UpdateChecker.TryParseSemVer("v0.0.1", out var v001));
        Assert.True(UpdateChecker.IsNewerVersion(v000, v001));
        Assert.False(UpdateChecker.IsNewerVersion(v000, v000));

        Assert.True(UpdateChecker.TryParseSemVer("v1.2.3", out var v123));
        Assert.True(UpdateChecker.TryParseSemVer("1.0.0", out var v100));
        Assert.True(UpdateChecker.IsNewerVersion(v100, v123));
        Assert.False(UpdateChecker.IsNewerVersion(v123, v100));
        Assert.False(UpdateChecker.IsNewerVersion(v100, v100));

        string sampleJson = """
        {
          "tag_name": "v1.1.0",
          "draft": false,
          "prerelease": false,
          "html_url": "https://github.com/incolb/brightscreen/releases/tag/v1.1.0",
          "body": "Auto update improvements",
          "assets": [
            { "name": "BrightScreen-v1.1.0-win-x64-Setup.exe", "browser_download_url": "https://example.com/setup.exe" },
            { "name": "BrightScreen-v1.1.0-win-x64-portable.exe", "browser_download_url": "https://example.com/portable.exe" },
            { "name": "SHA256SUMS.txt", "browser_download_url": "https://example.com/SHA256SUMS.txt" }
          ]
        }
        """;

        var rel = UpdateChecker.ParseReleaseJson(sampleJson);
        Assert.NotNull(rel);
        Assert.Equal("v1.1.0", rel!.TagName);
        Assert.Equal("https://example.com/setup.exe", rel.SetupAssetUrl);
        Assert.Equal("https://example.com/portable.exe", rel.PortableAssetUrl);
        Assert.Equal("https://example.com/SHA256SUMS.txt", rel.ChecksumsAssetUrl);

        // Verify SHA-256 parsing and file verification
        string tmpBin = Path.Combine(Path.GetTempPath(), $"bs_sha_{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllText(tmpBin, "BrightScreenReleasePayload");
            string expected = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(tmpBin))).ToLowerInvariant();
            string sums = $"0000000000000000000000000000000000000000000000000000000000000000  other.zip\n{expected}  BrightScreen-v1.1.0-win-x64-Setup.exe\n";

            string? parsed = UpdateChecker.ParseExpectedSha256(sums, "BrightScreen-v1.1.0-win-x64-Setup.exe");
            Assert.Equal(expected, parsed);
            Assert.True(UpdateChecker.VerifyFileSha256(tmpBin, parsed!));
            Assert.False(UpdateChecker.VerifyFileSha256(tmpBin, new string('0', 64)));
        }
        finally
        {
            if (File.Exists(tmpBin)) File.Delete(tmpBin);
        }
    }
}
