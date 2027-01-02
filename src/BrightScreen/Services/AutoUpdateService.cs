using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using BrightScreen.Core.Services;

namespace BrightScreen.Services;

public enum UpdateCheckStatus
{
    UpToDate,
    UpdateAvailable,
    Error
}

public sealed record UpdateCheckResult(
    UpdateCheckStatus Status,
    UpdateReleaseInfo? Release,
    string? ErrorMessage = null);

/// <summary>
/// Seamless zero-reinstall auto-updater backed by GitHub Releases (https://github.com/incolb/brightscreen).
/// - Checks latest release metadata via GitHub API.
/// - Downloads either the native Inno Setup installer (for installed copies) or portable binary (for portable copies).
/// - Verifies SHA-256 integrity against SHA256SUMS.txt before touching the current installation.
/// - Preserves 100% of user settings in %AppData%\BrightScreen\settings.json and relaunches automatically.
/// </summary>
public sealed class AutoUpdateService : IDisposable
{
    private readonly HttpClient _http;
    private readonly SemaphoreSlim _updateLock = new(1, 1);
    private string? _lastEtag;
    private UpdateReleaseInfo? _lastKnownRelease;
    private bool _disposed;

    public static Version CurrentVersion =>
        UpdateChecker.NormalizeVersion(Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0, 0));

    public static string CurrentVersionDisplay => UpdateChecker.FormatVersion(CurrentVersion);

    public AutoUpdateService()
    {
        _http = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(5)
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"BrightScreen/{CurrentVersion.Major}.{CurrentVersion.Minor}.{CurrentVersion.Build}");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    public async Task<UpdateCheckResult> CheckForUpdateAsync(CancellationToken ct = default)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(15));

            using var req = new HttpRequestMessage(HttpMethod.Get, UpdateChecker.LatestReleaseApiUrl);
            if (!string.IsNullOrEmpty(_lastEtag))
            {
                req.Headers.TryAddWithoutValidation("If-None-Match", _lastEtag);
            }

            using var resp = await _http.SendAsync(req, cts.Token).ConfigureAwait(false);
            if (resp.StatusCode == System.Net.HttpStatusCode.NotModified)
            {
                if (_lastKnownRelease is not null && UpdateChecker.IsNewerVersion(CurrentVersion, _lastKnownRelease.Version))
                {
                    return new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, _lastKnownRelease);
                }
                return new UpdateCheckResult(UpdateCheckStatus.UpToDate, _lastKnownRelease);
            }

            if (!resp.IsSuccessStatusCode)
            {
                return new UpdateCheckResult(UpdateCheckStatus.Error, null, $"HTTP {(int)resp.StatusCode}");
            }

            if (resp.Headers.ETag is not null)
            {
                _lastEtag = resp.Headers.ETag.ToString();
            }

            string json = await resp.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            var release = UpdateChecker.ParseReleaseJson(json);
            _lastKnownRelease = release;
            if (release is null)
            {
                return new UpdateCheckResult(UpdateCheckStatus.UpToDate, null);
            }

            if (UpdateChecker.IsNewerVersion(CurrentVersion, release.Version))
            {
                AppLogger.Info("AutoUpdate", $"New release found: {release.TagName} (current: {CurrentVersionDisplay})");
                return new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, release);
            }

            return new UpdateCheckResult(UpdateCheckStatus.UpToDate, release);
        }
        catch (Exception ex)
        {
            AppLogger.Warn("AutoUpdate", $"Update check skipped/failed: {ex.Message}");
            return new UpdateCheckResult(UpdateCheckStatus.Error, null, ex.Message);
        }
    }

    /// <summary>
    /// Downloads, SHA-256 verifies, and launches an in-place silent update worker that swaps
    /// BrightScreen seamlessly without user reinstall clicks and relaunches with --updated.
    /// </summary>
    public async Task<(bool Started, string? Error)> DownloadAndApplyAsync(
        UpdateReleaseInfo release,
        Action<string, int?>? statusProgress,
        Action prepareForRestart,
        CancellationToken ct = default)
    {
        if (!await _updateLock.WaitAsync(0, ct).ConfigureAwait(false))
        {
            return (false, "Update already in progress");
        }

        try
        {
            string? currentExe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(currentExe) || !File.Exists(currentExe))
            {
                return (false, "Executable path unavailable");
            }

            string appDir = Path.GetDirectoryName(currentExe)!;
            bool isSetupInstall = File.Exists(Path.Combine(appDir, "unins000.exe"));

            string? downloadUrl;
            string? fileName;
            bool useSetupInstaller;

            if (isSetupInstall && !string.IsNullOrWhiteSpace(release.SetupAssetUrl) && !string.IsNullOrWhiteSpace(release.SetupAssetName))
            {
                downloadUrl = release.SetupAssetUrl;
                fileName = release.SetupAssetName;
                useSetupInstaller = true;
            }
            else if (!string.IsNullOrWhiteSpace(release.PortableAssetUrl) && !string.IsNullOrWhiteSpace(release.PortableAssetName))
            {
                downloadUrl = release.PortableAssetUrl;
                fileName = release.PortableAssetName;
                useSetupInstaller = false;
            }
            else if (!string.IsNullOrWhiteSpace(release.SetupAssetUrl) && !string.IsNullOrWhiteSpace(release.SetupAssetName))
            {
                downloadUrl = release.SetupAssetUrl;
                fileName = release.SetupAssetName;
                useSetupInstaller = true;
            }
            else
            {
                return (false, "No compatible Windows x64 update asset found in release");
            }

            string updateDir = Path.Combine(Path.GetTempPath(), "BrightScreenUpdate", release.TagName);
            Directory.CreateDirectory(updateDir);
            string targetFile = Path.Combine(updateDir, Path.GetFileName(fileName));

            // 1. Stream download with live percentage updates
            statusProgress?.Invoke("downloading", 0);
            await DownloadFileWithProgressAsync(downloadUrl, targetFile, pct => statusProgress?.Invoke("downloading", pct), ct)
                .ConfigureAwait(false);

            // 2. Verify SHA-256 against SHA256SUMS.txt if published with release
            if (!string.IsNullOrWhiteSpace(release.ChecksumsAssetUrl))
            {
                statusProgress?.Invoke("verifying", 100);
                string checksums = await _http.GetStringAsync(release.ChecksumsAssetUrl, ct).ConfigureAwait(false);
                string? expectedHash = UpdateChecker.ParseExpectedSha256(checksums, fileName);
                if (!string.IsNullOrWhiteSpace(expectedHash))
                {
                    if (!UpdateChecker.VerifyFileSha256(targetFile, expectedHash))
                    {
                        try { File.Delete(targetFile); } catch { }
                        AppLogger.Error("AutoUpdate", $"SHA-256 verification failed for {fileName}");
                        return (false, "SHA-256 checksum mismatch");
                    }
                    AppLogger.Info("AutoUpdate", $"SHA-256 verified for {fileName}");
                }
            }

            // 3. Stage the headless in-place updater script
            statusProgress?.Invoke("applying", 100);
            string workerScript = Path.Combine(updateDir, "apply_update.ps1");
            int currentPid = Environment.ProcessId;
            string versionClean = $"{release.Version.Major}.{release.Version.Minor}.{release.Version.Build}";

            string scriptBody = useSetupInstaller
                ? BuildSetupUpgradeScript(currentPid, targetFile, currentExe, updateDir)
                : BuildPortableSwapScript(currentPid, targetFile, currentExe, versionClean, updateDir);

            await File.WriteAllTextAsync(workerScript, scriptBody, ct).ConfigureAwait(false);

            // 4. Persist all user settings & pre-update backup BEFORE launching handoff
            prepareForRestart();

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -File \"{workerScript}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = updateDir
            };

            Process.Start(psi);
            AppLogger.Info("AutoUpdate", $"Launched seamless in-place updater ({(useSetupInstaller ? "Setup" : "Portable")}) for {release.TagName}");
            return (true, null);
        }
        catch (Exception ex)
        {
            AppLogger.Error("AutoUpdate", "Failed applying update", ex);
            return (false, ex.Message);
        }
        finally
        {
            _updateLock.Release();
        }
    }

    private async Task DownloadFileWithProgressAsync(
        string url,
        string destinationPath,
        Action<int> onPercent,
        CancellationToken ct)
    {
        using var resp = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();

        long? totalBytes = resp.Content.Headers.ContentLength;
        string tempDownload = destinationPath + ".part";

        await using (var remoteStream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
        await using (var fileStream = new FileStream(tempDownload, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            byte[] buffer = new byte[81920];
            long received = 0;
            int lastReported = -1;

            while (true)
            {
                int read = await remoteStream.ReadAsync(buffer, ct).ConfigureAwait(false);
                if (read == 0) break;

                await fileStream.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                received += read;

                if (totalBytes is > 0)
                {
                    int pct = (int)System.Math.Clamp((received * 100L) / totalBytes.Value, 0, 100);
                    if (pct != lastReported)
                    {
                        lastReported = pct;
                        onPercent(pct);
                    }
                }
            }
        }

        File.Move(tempDownload, destinationPath, overwrite: true);
        onPercent(100);
    }

    private static string EscapePsSingleQuoted(string value) => value.Replace("'", "''");

    private static string BuildSetupUpgradeScript(int pid, string setupExe, string installedExe, string updateDir)
    {
        string sSetup = EscapePsSingleQuoted(setupExe);
        string sExe = EscapePsSingleQuoted(installedExe);
        string sDir = EscapePsSingleQuoted(updateDir);

        return $@"
$ErrorActionPreference = 'SilentlyContinue'
$oldPid = {pid}
for ($i = 0; $i -lt 60; $i++) {{
    if (-not (Get-Process -Id $oldPid -ErrorAction SilentlyContinue)) {{ break }}
    Start-Sleep -Milliseconds 250
}}
Stop-Process -Id $oldPid -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300

# Silent in-place upgrade preserves install dir, user shortcuts, and %AppData%\BrightScreen\settings.json
$p = Start-Process -FilePath '{sSetup}' -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS' -Wait -PassThru
Start-Sleep -Milliseconds 400

if (Test-Path '{sExe}') {{
    Start-Process -FilePath '{sExe}' -ArgumentList '--updated'
}}

Start-Sleep -Seconds 2
Remove-Item -Path '{sDir}' -Recurse -Force -ErrorAction SilentlyContinue
";
    }

    private static string BuildPortableSwapScript(int pid, string newExe, string currentExe, string versionClean, string updateDir)
    {
        string sNew = EscapePsSingleQuoted(newExe);
        string sCur = EscapePsSingleQuoted(currentExe);
        string sDir = EscapePsSingleQuoted(updateDir);
        string sVer = EscapePsSingleQuoted(versionClean);

        return $@"
$ErrorActionPreference = 'Stop'
$oldPid = {pid}
for ($i = 0; $i -lt 60; $i++) {{
    if (-not (Get-Process -Id $oldPid -ErrorAction SilentlyContinue)) {{ break }}
    Start-Sleep -Milliseconds 250
}}
Stop-Process -Id $oldPid -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 350

$backupExe = '{sCur}.old'
try {{
    if (Test-Path $backupExe) {{ Remove-Item $backupExe -Force -ErrorAction SilentlyContinue }}
    Move-Item -Path '{sCur}' -Destination $backupExe -Force
    Move-Item -Path '{sNew}' -Destination '{sCur}' -Force

    # Keep script-install registry version accurate if present
    $reg = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\BrightScreen'
    if (Test-Path $reg) {{
        Set-ItemProperty -Path $reg -Name 'DisplayVersion' -Value '{sVer}' -ErrorAction SilentlyContinue
        $sizeKB = [int][Math]::Ceiling((Get-Item '{sCur}').Length / 1KB)
        Set-ItemProperty -Path $reg -Name 'EstimatedSize' -Value $sizeKB -Type DWord -ErrorAction SilentlyContinue
    }}
}} catch {{
    # Atomic rollback if replacement was blocked
    if ((Test-Path $backupExe) -and -not (Test-Path '{sCur}')) {{
        Move-Item -Path $backupExe -Destination '{sCur}' -Force -ErrorAction SilentlyContinue
    }}
}}

if (Test-Path '{sCur}') {{
    Start-Process -FilePath '{sCur}' -ArgumentList '--updated'
}}

Start-Sleep -Seconds 2
Remove-Item -Path $backupExe -Force -ErrorAction SilentlyContinue
Remove-Item -Path '{sDir}' -Recurse -Force -ErrorAction SilentlyContinue
";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _http.Dispose();
        _updateLock.Dispose();
    }
}
