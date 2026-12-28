using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using Dex.Models;
using Dex.Services;

namespace Dex.Tests;

public sealed class UpdateServiceTests
{
    [Theory]
    [InlineData("DEX-v1.0.5-win-x64.exe", true)]
    [InlineData("dex-v2.0.0-win-x64.exe", true)]
    [InlineData("DEX-v1.0.5.zip", false)]
    [InlineData("Legacy-v1.0.5-win-x64.exe", false)]
    [InlineData("setup.exe", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsDexInstallerAssetName_MatchesVersionedWindowsInstaller(string? assetName, bool expected)
    {
        Assert.Equal(expected, UpdateService.IsDexInstallerAssetName(assetName));
    }

    [Theory]
    [InlineData("1.0.0", "v1.0.1", true)]
    [InlineData("1.2.0", "v1.10.0", true)]
    [InlineData("1.0.0", "v1.0.0", false)]
    [InlineData("1.10.0", "v1.2.0", false)]
    [InlineData("bad", "v1.2.0", false)]
    [InlineData("1.0.0", "not-a-tag", false)]
    public void IsNewerVersion_UsesNumericVersionParts(string current, string candidate, bool expected) =>
        Assert.Equal(expected, UpdateService.IsNewerVersion(current, candidate));

    [Fact]
    public void CompareVersions_ComparesNumericPartsAndEqualVersions()
    {
        Assert.True(UpdateService.CompareVersions("1.10.0", "1.2.0") > 0);
        Assert.Equal(0, UpdateService.CompareVersions("v1.2.0", "1.2.0"));
    }

    [Fact]
    public void ParseExpectedSha256_SupportsGnuAndPowerShellFormats()
    {
        const string hashA = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        const string hashB = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
        const string hashC = "cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc";
        var content = $"{hashA}  DEX-v1.0.1-win-x64.exe\n{hashB} *./artifacts/DEX-v1.0.2-win-x64.exe\nSHA256 {hashC} C:\\build\\DEX-v1.0.3-win-x64.exe";
        Assert.Equal(hashA, UpdateService.ParseExpectedSha256(content, "dex-v1.0.1-win-x64.exe"));
        Assert.Equal(hashB, UpdateService.ParseExpectedSha256(content, "DEX-v1.0.2-win-x64.exe"));
        Assert.Equal(hashC, UpdateService.ParseExpectedSha256(content, "DEX-v1.0.3-win-x64.exe"));
        var formattedList = $"Algorithm : SHA256\nHash : {hashC}\nPath : C:\\build\\DEX-v1.0.3-win-x64.exe";
        Assert.Equal(hashC, UpdateService.ParseExpectedSha256(formattedList, "DEX-v1.0.3-win-x64.exe"));
        Assert.Null(UpdateService.ParseExpectedSha256(content, "missing.exe"));
    }

    [Fact]
    public async Task CheckForUpdateAsync_DetectsNewReleaseWithExeAndChecksums()
    {
        var version = UpdateService.GetCurrentAppVersion();
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK, ReleaseJson(NextVersion(version))));
        var service = new UpdateService(new HttpClient(handler));
        var result = await service.CheckForUpdateAsync("owner/repo");
        Assert.True(result.IsUpdateAvailable);
        Assert.Equal("DEX-v" + NextVersion(version) + "-win-x64.exe", result.Update!.ExeAssetName);
        Assert.NotNull(result.Update.ChecksumsDownloadUrl);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task CheckForUpdateAsync_IgnoresDraftsAndPrereleases(bool draft, bool prerelease)
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK, ReleaseJson("99.0.0", draft, prerelease)));
        var result = await new UpdateService(new HttpClient(handler)).CheckForUpdateAsync("owner/repo");
        Assert.False(result.IsUpdateAvailable);
    }

    [Fact]
    public async Task CheckForUpdateAsync_ReportsUpToDateAndGracefulHttpErrors()
    {
        var current = UpdateService.GetCurrentAppVersion();
        var currentResult = await new UpdateService(new HttpClient(
            new StubHandler(_ => Json(HttpStatusCode.OK, ReleaseJson(current)))))
            .CheckForUpdateAsync("owner/repo");
        Assert.False(currentResult.IsUpdateAvailable);
        Assert.Contains("up to date", currentResult.StatusMessage, StringComparison.OrdinalIgnoreCase);

        var missing = await new UpdateService(new HttpClient(
            new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound))))
            .CheckForUpdateAsync("owner/repo");
        Assert.True(missing.IsError);

        var offline = await new UpdateService(new HttpClient(
            new StubHandler(_ => throw new HttpRequestException("offline"))))
            .CheckForUpdateAsync("owner/repo");
        Assert.True(offline.IsError);
    }

    [Fact]
    public async Task DownloadAndVerifyUpdateAsync_WritesFileWhenChecksumMatches()
    {
        var bytes = Encoding.UTF8.GetBytes("verified DEX update");
        var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        var handler = new StubHandler(request =>
        {
            if (request.RequestUri!.AbsoluteUri.EndsWith("SHA256SUMS.txt"))
                return new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent($"{hash}  DEX-v9.9.9-win-x64.exe") };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        });
        var service = new UpdateService(new HttpClient(handler));
        var info = TestUpdate("DEX-v9.9.9-win-x64.exe");
        var path = await service.DownloadAndVerifyUpdateAsync(info);
        try { Assert.Equal(bytes, await File.ReadAllBytesAsync(path)); }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task DownloadAndVerifyUpdateAsync_DeletesTamperedDownloadAndThrows()
    {
        var bytes = Encoding.UTF8.GetBytes("tampered update");
        var expected = new string('0', 64);
        var handler = new StubHandler(request =>
        {
            if (request.RequestUri!.AbsoluteUri.EndsWith("SHA256SUMS.txt"))
                return new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent($"{expected}  DEX-v9.9.9-win-x64.exe") };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        });
        var service = new UpdateService(new HttpClient(handler));
        var info = TestUpdate("DEX-v9.9.9-win-x64.exe");
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DEX", "Updates");
        var temporary = Path.Combine(directory, info.ExeAssetName + ".download");
        await Assert.ThrowsAsync<InvalidDataException>(() => service.DownloadAndVerifyUpdateAsync(info));
        Assert.False(File.Exists(temporary));
    }

    [Fact]
    public void CanSelfReplaceCurrentExecutable_RejectsDotnetAndAllowsWritableDEXExe()
    {
        Assert.False(UpdateService.CanSelfReplaceCurrentExecutable(@"C:\Program Files\dotnet\dotnet.exe"));
        var directory = Path.Combine(Path.GetTempPath(), "DEX.UpdateTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var exe = Path.Combine(directory, "DEX.exe");
            File.WriteAllText(exe, "placeholder");
            Assert.True(UpdateService.CanSelfReplaceCurrentExecutable(exe));
        }
        finally { Directory.Delete(directory, true); }
    }

    private static UpdateInfo TestUpdate(string asset) =>
        new("1.0.0", "9.9.9", "v9.9.9", "https://github.com/owner/repo/releases/tag/v9.9.9",
            "DEX 9.9.9", "https://download.test/DEX.exe", asset,
            "https://download.test/SHA256SUMS.txt", 0);

    private static string NextVersion(string version)
    {
        var parts = version.Split('.');
        return $"{parts[0]}.{parts[1]}.{int.Parse(parts[2]) + 1}";
    }

    private static string ReleaseJson(string tag, bool draft = false, bool prerelease = false) =>
        $$"""{"tag_name":"v{{tag}}","name":"DEX {{tag}}","html_url":"https://github.com/owner/repo/releases/tag/v{{tag}}","draft":{{draft.ToString().ToLowerInvariant()}},"prerelease":{{prerelease.ToString().ToLowerInvariant()}},"assets":[{"name":"DEX-v{{tag}}-win-x64.exe","browser_download_url":"https://download.test/DEX-v{{tag}}-win-x64.exe","size":123},{"name":"SHA256SUMS.txt","browser_download_url":"https://download.test/SHA256SUMS.txt","size":80}]}""";

    private static HttpResponseMessage Json(HttpStatusCode status, string value) =>
        new(status) { Content = new StringContent(value, Encoding.UTF8, "application/json") };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(response(request));
    }
}
