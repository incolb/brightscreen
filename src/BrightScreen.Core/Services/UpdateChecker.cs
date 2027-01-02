using System.Security.Cryptography;
using System.Text.Json;

namespace BrightScreen.Core.Services;

public sealed record UpdateReleaseInfo(
    Version Version,
    string TagName,
    string ReleaseNotes,
    string HtmlUrl,
    string? SetupAssetUrl,
    string? SetupAssetName,
    string? PortableAssetUrl,
    string? PortableAssetName,
    string? ChecksumsAssetUrl);

/// <summary>
/// Pure, testable GitHub Releases version comparator, asset selector, and SHA-256 integrity verifier
/// targeting https://github.com/incolb/brightscreen.
/// </summary>
public static class UpdateChecker
{
    public const string RepoOwner = "incolb";
    public const string RepoName = "brightscreen";
    public const string RepoUrl = "https://github.com/incolb/brightscreen";
    public const string ReleasesPageUrl = "https://github.com/incolb/brightscreen/releases";
    public const string LatestReleaseApiUrl = "https://api.github.com/repos/incolb/brightscreen/releases/latest";

    public static bool TryParseSemVer(string? tag, out Version version)
    {
        version = new Version(0, 0, 0, 0);
        if (string.IsNullOrWhiteSpace(tag)) return false;

        string clean = tag.Trim();
        if (clean.StartsWith('v') || clean.StartsWith('V'))
        {
            clean = clean[1..];
        }

        int dashIdx = clean.IndexOfAny(['-', '+']);
        if (dashIdx >= 0)
        {
            clean = clean[..dashIdx];
        }

        var parts = clean.Split('.');
        if (parts.Length is < 2 or > 4) return false;

        int[] nums = new int[4];
        for (int i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int n)) return false;
            nums[i] = n;
        }

        version = new Version(nums[0], nums[1], nums[2], nums[3]);
        return true;
    }

    public static Version NormalizeVersion(Version? v)
    {
        if (v is null) return new Version(0, 0, 0, 0);
        return new Version(
            System.Math.Max(0, v.Major),
            System.Math.Max(0, v.Minor),
            System.Math.Max(0, v.Build),
            System.Math.Max(0, v.Revision));
    }

    public static bool IsNewerVersion(Version? current, Version? candidate)
    {
        return NormalizeVersion(candidate) > NormalizeVersion(current);
    }

    public static string FormatVersion(Version? v)
    {
        var n = NormalizeVersion(v);
        return n.Revision > 0
            ? $"v{n.Major}.{n.Minor}.{n.Build}.{n.Revision}"
            : $"v{n.Major}.{n.Minor}.{n.Build}";
    }

    public static UpdateReleaseInfo? ParseReleaseJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        if (root.TryGetProperty("draft", out var draftProp) && draftProp.ValueKind == JsonValueKind.True)
            return null;
        if (root.TryGetProperty("prerelease", out var preProp) && preProp.ValueKind == JsonValueKind.True)
            return null;

        string tag = root.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() ?? string.Empty : string.Empty;
        if (!TryParseSemVer(tag, out var parsedVersion))
            return null;

        // Only consume stable releases, even when a preview was marked as latest.
        if (tag.Contains('-')) return null;

        string body = root.TryGetProperty("body", out var bodyProp) ? bodyProp.GetString() ?? string.Empty : string.Empty;
        string htmlUrl = root.TryGetProperty("html_url", out var urlProp) ? urlProp.GetString() ?? ReleasesPageUrl : ReleasesPageUrl;

        string? setupUrl = null, setupName = null;
        string? portableUrl = null, portableName = null;
        string? checksumsUrl = null;

        if (root.TryGetProperty("assets", out var assetsProp) && assetsProp.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assetsProp.EnumerateArray())
            {
                string name = asset.TryGetProperty("name", out var nProp) ? nProp.GetString() ?? string.Empty : string.Empty;
                string dlUrl = asset.TryGetProperty("browser_download_url", out var dProp) ? dProp.GetString() ?? string.Empty : string.Empty;
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(dlUrl)) continue;

                if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
                {
                    checksumsUrl = dlUrl;
                }
                else if (name.Equals($"BrightScreen-{tag}-win-x64-Setup.exe", StringComparison.OrdinalIgnoreCase))
                {
                    setupUrl = dlUrl;
                    setupName = name;
                }
                else if (name.Equals($"BrightScreen-{tag}-win-x64-portable.exe", StringComparison.OrdinalIgnoreCase)
                         || (portableUrl is null && name.Equals("BrightScreen.exe", StringComparison.OrdinalIgnoreCase)))
                {
                    portableUrl = dlUrl;
                    portableName = name;
                }
            }
        }

        if (checksumsUrl is null || (setupUrl is null && portableUrl is null)) return null;

        return new UpdateReleaseInfo(
            parsedVersion,
            tag,
            body,
            htmlUrl,
            setupUrl,
            setupName,
            portableUrl,
            portableName,
            checksumsUrl);
    }

    public static string? ParseExpectedSha256(string checksumsText, string targetFileName)
    {
        if (string.IsNullOrWhiteSpace(checksumsText) || string.IsNullOrWhiteSpace(targetFileName))
            return null;

        string target = Path.GetFileName(targetFileName).Trim();
        string? result = null;
        var lines = checksumsText.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        foreach (string rawLine in lines)
        {
            string line = rawLine.Trim();
            var parts = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2 || !string.Equals(parts[^1].TrimStart('*'), target, StringComparison.OrdinalIgnoreCase))
                continue;

            // One exact entry per release asset. Never pick between competing hashes.
            if (parts.Length != 2 || result is not null || parts[0].Length != 64 || !parts[0].All(Uri.IsHexDigit))
                return null;
            result = parts[0].ToLowerInvariant();
        }

        return result;
    }

    public static bool VerifyFileSha256(string filePath, string expectedHex)
    {
        if (!File.Exists(filePath) || string.IsNullOrWhiteSpace(expectedHex))
            return false;

        using var stream = File.OpenRead(filePath);
        byte[] hashBytes = SHA256.HashData(stream);
        string actualHex = Convert.ToHexString(hashBytes).ToLowerInvariant();
        return string.Equals(actualHex, expectedHex.Trim().ToLowerInvariant(), StringComparison.OrdinalIgnoreCase);
    }
}
