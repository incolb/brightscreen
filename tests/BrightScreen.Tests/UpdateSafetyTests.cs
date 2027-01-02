using System.Text.Json;
using BrightScreen.Core.Services;
using Xunit;

namespace BrightScreen.Tests;

public class UpdateSafetyTests
{
    private const string Portable = "BrightScreen-v1.2.3-win-x64-portable.exe";
    private const string Manifest = "SHA256SUMS.txt";

    private static UpdateReleaseInfo? Parse(string tag, params string[] names) =>
        UpdateChecker.ParseReleaseJson(JsonSerializer.Serialize(new
        {
            tag_name = tag,
            assets = names.Select(name => new { name, browser_download_url = "https://example.org/" + name })
        }));

    [Theory]
    [InlineData("v1..2")]
    [InlineData("v1.2.")]
    [InlineData("v.1.2.3")]
    [InlineData("v1. 2.3")]
    public void MissingOrInvalidVersionFieldsAreRejected(string tag) =>
        Assert.False(UpdateChecker.TryParseSemVer(tag, out _));

    [Fact]
    public void InstalledReleaseDoesNotRepeat()
    {
        var release = Assert.IsType<UpdateReleaseInfo>(Parse("v1.2.3", Manifest, Portable));
        Assert.False(UpdateChecker.IsNewerVersion(new Version(1, 2, 3, 0), release.Version));
        Assert.True(UpdateChecker.IsNewerVersion(new Version(1, 2, 2), release.Version));
    }

    [Fact]
    public void IncompleteReleaseIsIgnored() =>
        Assert.Null(Parse("v1.2.3", Portable));

    [Fact]
    public void PreviewDoesNotReplaceStableVersion() =>
        Assert.Null(Parse("v1.2.3-beta", Manifest, "BrightScreen-v1.2.3-beta-win-x64-portable.exe"));

    [Theory]
    [InlineData("BrightScreen-v1.2.3-win-arm64-Setup.exe")]
    [InlineData("BrightScreen-v1.2.2-win-x64-portable.exe")]
    [InlineData("Other-Setup.exe")]
    public void OtherPackagesAreIgnored(string name) =>
        Assert.Null(Parse("v1.2.3", Manifest, name));

    [Fact]
    public void VersionedPortableWinsOverLegacyNameInBothOrders()
    {
        Assert.Equal(Portable, Parse("v1.2.3", Manifest, Portable, "BrightScreen.exe")?.PortableAssetName);
        Assert.Equal(Portable, Parse("v1.2.3", Manifest, "BrightScreen.exe", Portable)?.PortableAssetName);
    }

    [Fact]
    public void ManifestRequiresOneExactFileName()
    {
        string hash = new string('a', 64);
        string entry = $"{hash}  {Portable}";
        Assert.Equal(hash, UpdateChecker.ParseExpectedSha256($"{hash} *{Portable}\r\n", Portable));
        Assert.Null(UpdateChecker.ParseExpectedSha256($"{entry}\n{entry}", Portable));
        Assert.Null(UpdateChecker.ParseExpectedSha256($"{hash}  other/{Portable}", Portable));
        Assert.Null(UpdateChecker.ParseExpectedSha256($"{hash}  other.exe", Portable));
        Assert.Null(UpdateChecker.ParseExpectedSha256($"invalid  {Portable}", Portable));
    }
}
