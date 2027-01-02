using System.Collections.Concurrent;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using BrightScreen.Core.Models;
using BrightScreen.Core.Services;

namespace BrightScreen.Services;

/// <summary>
/// Loads and applies the user's chosen AppIconVariant (Warm Sun or Monochrome Glass)
/// live across all open windows (Windows Taskbar + Alt-Tab), System Tray icon, in-app header,
/// Start Menu shortcut, and Windows Settings Installed Apps registry entry.
/// </summary>
public static class AppIconService
{
    private const uint SHCNE_ASSOCCHANGED = 0x08000000;
    private const uint SHCNF_IDLIST = 0x0000;

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(uint wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

    public static string GetPackUri(AppIconVariant variant) => variant switch
    {
        AppIconVariant.MonochromeGlass => "pack://application:,,,/Assets/BrightScreenMono.ico",
        _ => "pack://application:,,,/Assets/BrightScreenWarm.ico"
    };

    private static readonly ConcurrentDictionary<AppIconVariant, ImageSource> CachedImages = new();

    public static ImageSource GetWpfImageSource(AppIconVariant variant)
    {
        return CachedImages.GetOrAdd(variant, v =>
        {
            var uri = new Uri(GetPackUri(v), UriKind.Absolute);
            var decoder = new IconBitmapDecoder(uri, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var bestFrame = decoder.Frames
                .OrderByDescending(f => f.PixelWidth)
                .First();
            if (bestFrame.CanFreeze) bestFrame.Freeze();
            return bestFrame;
        });
    }

    public static Icon CreateDrawingIcon(AppIconVariant variant)
    {
        try
        {
            var uri = new Uri(GetPackUri(variant), UriKind.Absolute);
            var streamInfo = System.Windows.Application.GetResourceStream(uri);
            if (streamInfo?.Stream is not null)
            {
                using var stream = streamInfo.Stream;
                return new Icon(stream, new System.Drawing.Size(32, 32));
            }
        }
        catch (Exception ex)
        {
            AppLogger.Warn("AppIconService", $"Failed loading embedded icon stream: {ex.Message}");
        }

        return TrayIconService.CreateCrispSunIcon();
    }

    public static void ApplyToAllWindows(AppIconVariant variant)
    {
        var app = System.Windows.Application.Current;
        if (app is null) return;

        var img = GetWpfImageSource(variant);
        foreach (Window win in app.Windows)
        {
            try
            {
                win.Icon = img;
            }
            catch { }
        }
    }

    /// <summary>
    /// Updates the installed Start Menu shortcut &amp; Windows Installed Apps DisplayIcon asynchronously
    /// so Windows Explorer &amp; Start Search reflect the user's chosen icon variant cleanly.
    /// </summary>
    public static void SyncWindowsShortcutsAsync(AppIconVariant variant)
    {
        _ = Task.Run(() =>
        {
            try
            {
                string installDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Programs",
                    "BrightScreen");

                if (!Directory.Exists(installDir)) return;

                string targetIconFile = Path.Combine(
                    installDir,
                    variant == AppIconVariant.MonochromeGlass ? "BrightScreenMono.ico" : "BrightScreenWarm.ico");

                // Ensure the chosen .ico file exists in the install folder (extract from embedded resource if needed)
                if (!File.Exists(targetIconFile))
                {
                    var dispatcher = System.Windows.Application.Current?.Dispatcher;
                    byte[]? icoBytes = null;
                    dispatcher?.Invoke(() =>
                    {
                        var info = System.Windows.Application.GetResourceStream(new Uri(GetPackUri(variant), UriKind.Absolute));
                        if (info?.Stream is not null)
                        {
                            using var ms = new MemoryStream();
                            info.Stream.CopyTo(ms);
                            icoBytes = ms.ToArray();
                        }
                    });
                    if (icoBytes is { Length: > 0 })
                    {
                        File.WriteAllBytes(targetIconFile, icoBytes);
                    }
                }

                if (!File.Exists(targetIconFile)) return;

                // Update HKCU Uninstall DisplayIcon (both script-based and Inno Setup installer keys)
                bool anyChanged = false;
                foreach (string regPath in new[]
                {
                    @"Software\Microsoft\Windows\CurrentVersion\Uninstall\BrightScreen",
                    @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{B8E4C7A2-6F1D-4E9B-9A3C-5D2F1E8B7A01}_is1"
                })
                {
                    try
                    {
                        using var key = Registry.CurrentUser.OpenSubKey(regPath, writable: true);
                        if (key is not null)
                        {
                            string? existing = key.GetValue("DisplayIcon") as string;
                            if (!string.Equals(existing, targetIconFile, StringComparison.OrdinalIgnoreCase))
                            {
                                key.SetValue("DisplayIcon", targetIconFile);
                                anyChanged = true;
                            }
                        }
                    }
                    catch { }
                }

                // Update Desktop & Start Menu shortcut icons via WScript.Shell COM only if different
                string desiredLoc = $"{targetIconFile},0";
                var shortcutPaths = new[]
                {
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "BrightScreen.lnk"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Start Menu\Programs\BrightScreen\BrightScreen.lnk"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Start Menu\Programs\BrightScreen.lnk")
                };

                Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType is not null)
                {
                    dynamic? shell = Activator.CreateInstance(shellType);
                    if (shell is not null)
                    {
                        try
                        {
                            foreach (string shortcutPath in shortcutPaths)
                            {
                                if (!File.Exists(shortcutPath)) continue;
                                dynamic shortcut = shell.CreateShortcut(shortcutPath);
                                string currentLoc = shortcut.IconLocation as string ?? string.Empty;
                                if (!string.Equals(currentLoc, desiredLoc, StringComparison.OrdinalIgnoreCase))
                                {
                                    shortcut.IconLocation = desiredLoc;
                                    shortcut.Save();
                                    anyChanged = true;
                                }
                                Marshal.FinalReleaseComObject(shortcut);
                            }
                        }
                        finally
                        {
                            Marshal.FinalReleaseComObject(shell);
                        }
                    }
                }

                if (anyChanged)
                {
                    SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warn("AppIconService", $"Could not update Windows shortcut icon: {ex.Message}");
            }
        });
    }
}
