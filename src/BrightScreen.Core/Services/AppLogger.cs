using System.Text;

namespace BrightScreen.Core.Services;

/// <summary>
/// Lightweight, zero-throw rotating diagnostic logger stored in %AppData%\BrightScreen\brightscreen.log.
/// Keeps file size capped (~256 KB) so it never bloats disk while making field issues easy to diagnose.
/// </summary>
public static class AppLogger
{
    private const long MaxBytes = 256 * 1024;
    private static readonly object SyncLock = new();
    private static readonly string LogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "BrightScreen",
        "brightscreen.log");

    public static void Info(string area, string message) => Write("INFO", area, message);
    public static void Warn(string area, string message) => Write("WARN", area, message);
    public static void Error(string area, string message, Exception? ex = null)
        => Write("ERROR", area, ex is null ? message : $"{message} :: {ex}");

    private static void Write(string level, string area, string message)
    {
        try
        {
            lock (SyncLock)
            {
                string? dir = Path.GetDirectoryName(LogPath);
                if (!string.IsNullOrWhiteSpace(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                if (File.Exists(LogPath) && new FileInfo(LogPath).Length > MaxBytes)
                {
                    string prev = LogPath + ".prev";
                    File.Move(LogPath, prev, overwrite: true);
                }

                string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{level}] [{area}] {message}{Environment.NewLine}";
                File.AppendAllText(LogPath, line, Encoding.UTF8);
            }
        }
        catch
        {
            // Logging must never crash the application
        }
    }
}
