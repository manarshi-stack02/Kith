using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Dex.Models;

namespace Dex.Services;

/// <summary>GitHub Releases updater. This service deliberately has no WPF dependencies.</summary>
public sealed class UpdateService
{
    private const string UserAgent = "DEX-Desktop-Updater";
    private readonly HttpClient _httpClient;

    public UpdateService(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        if (!_httpClient.DefaultRequestHeaders.UserAgent.Any())
            _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        _httpClient.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    public static string GetCurrentAppVersion()
    {
        var assembly = typeof(UpdateService).Assembly;
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var clean = (informational ?? assembly.GetName().Version?.ToString(3) ?? "1.0.0").Split('+')[0];
        return NormalizeVersion(clean);
    }

    public static int CompareVersions(string a, string b)
    {
        var left = ParseVersion(a);
        var right = ParseVersion(b);
        for (var i = 0; i < 3; i++)
        {
            var comparison = left[i].CompareTo(right[i]);
            if (comparison != 0) return comparison;
        }
        return 0;
    }

    public static bool IsNewerVersion(string currentVersion, string candidateTag)
    {
        try { return CompareVersions(currentVersion, candidateTag) < 0; }
        catch (Exception ex) when (ex is FormatException or OverflowException) { return false; }
    }

    private static string NormalizeVersion(string value)
    {
        var parts = ParseVersion(value);
        return $"{parts[0]}.{parts[1]}.{parts[2]}";
    }

    private static int[] ParseVersion(string value)
    {
        var candidate = (value ?? string.Empty).Trim();
        if (candidate.StartsWith('v') || candidate.StartsWith('V')) candidate = candidate[1..];
        candidate = candidate.Split('+')[0];
        var match = Regex.Match(candidate, @"^(\d+)\.(\d+)\.(\d+)(?:-[0-9A-Za-z.-]+)?$");
        if (!match.Success) throw new FormatException("Version must contain numeric major.minor.patch parts.");
        return [int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value), int.Parse(match.Groups[3].Value)];
    }

    public async Task<UpdateCheckResult> CheckForUpdateAsync(string repository, CancellationToken ct = default)
    {
        if (!Regex.IsMatch(repository ?? string.Empty, @"^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$"))
            return new(false, null, "Release repository must use owner/repo format.", true);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(12));
        var requestToken = timeoutCts.Token;
        try
        {
            using var response = await _httpClient.GetAsync(
                $"https://api.github.com/repos/{repository}/releases/latest",
                HttpCompletionOption.ResponseHeadersRead, requestToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return new(false, null, "No public release was found for this repository.", true);
            if (response.StatusCode == HttpStatusCode.Forbidden || (int)response.StatusCode == 429)
                return new(false, null, "GitHub rate limit reached. Please try again later.", true);
            if (!response.IsSuccessStatusCode)
                return new(false, null, $"GitHub returned HTTP {(int)response.StatusCode}.", true);

            await using var stream = await response.Content.ReadAsStreamAsync(requestToken).ConfigureAwait(false);
            using var json = await JsonDocument.ParseAsync(stream, cancellationToken: requestToken).ConfigureAwait(false);
            var root = json.RootElement;
            if (root.TryGetProperty("draft", out var draft) && draft.GetBoolean() ||
                root.TryGetProperty("prerelease", out var prerelease) && prerelease.GetBoolean())
                return new(false, null, "No stable release is currently available.");

            var tag = root.TryGetProperty("tag_name", out var tagElement) ? tagElement.GetString() ?? "" : "";
            var title = root.TryGetProperty("name", out var nameElement) ? nameElement.GetString() ?? tag : tag;
            var notesUrl = root.TryGetProperty("html_url", out var htmlElement) ? htmlElement.GetString() ?? "" : "";
            string? exeUrl = null, exeName = null, checksumsUrl = null;
            long exeSize = 0;
            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                var all = assets.EnumerateArray().ToList();
                var exe = all.FirstOrDefault(a => IsDexInstallerAssetName(GetAssetName(a)));
                if (exe.ValueKind == JsonValueKind.Undefined)
                    exe = all.FirstOrDefault(a => GetAssetName(a).EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
                var sums = all.FirstOrDefault(a => string.Equals(GetAssetName(a), "SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase));
                if (exe.ValueKind != JsonValueKind.Undefined)
                {
                    exeName = GetAssetName(exe);
                    exeUrl = exe.TryGetProperty("browser_download_url", out var url) ? url.GetString() : null;
                    exeSize = exe.TryGetProperty("size", out var size) && size.TryGetInt64(out var bytes) ? bytes : 0;
                }
                if (sums.ValueKind != JsonValueKind.Undefined &&
                    sums.TryGetProperty("browser_download_url", out var sumsUrl))
                    checksumsUrl = sumsUrl.GetString();
            }

            if (string.IsNullOrWhiteSpace(tag) || !IsNewerVersion(GetCurrentAppVersion(), tag))
                return new(false, null, "DEX is up to date.");
            if (string.IsNullOrWhiteSpace(exeUrl) || string.IsNullOrWhiteSpace(exeName))
                return new(false, null, "A newer release exists, but its Windows EXE asset is missing.", true);

            var info = new UpdateInfo(GetCurrentAppVersion(), NormalizeVersion(tag), tag, notesUrl,
                title, exeUrl, exeName, checksumsUrl, exeSize);
            return new(true, info, $"DEX v{info.LatestVersion} is available.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new(false, null, "GitHub did not respond in time. Check your connection and try again.", true);
        }
        catch (OperationCanceledException) { throw; }
        catch (HttpRequestException)
        {
            return new(false, null, "Could not connect to GitHub. Check your internet connection.", true);
        }
        catch (JsonException)
        {
            return new(false, null, "GitHub returned an invalid release response.", true);
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException)
        {
            return new(false, null, "The latest GitHub release has an invalid version or asset description.", true);
        }
    }

    /// <summary>Recognises the versioned DEX Windows installer release asset.</summary>
    public static bool IsDexInstallerAssetName(string? assetName) =>
        !string.IsNullOrWhiteSpace(assetName) &&
        assetName.StartsWith("DEX-v", StringComparison.OrdinalIgnoreCase) &&
        assetName.EndsWith("-win-x64.exe", StringComparison.OrdinalIgnoreCase);

    private static string GetAssetName(JsonElement asset) =>
        asset.TryGetProperty("name", out var name) ? name.GetString() ?? "" : "";

    public static string? ParseExpectedSha256(string checksumsText, string targetAssetName)
    {
        if (string.IsNullOrWhiteSpace(checksumsText) || string.IsNullOrWhiteSpace(targetAssetName))
            return null;

        string? pendingPowerShellHash = null;
        foreach (var rawLine in checksumsText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim();
            var hashMatch = Regex.Match(line, @"(?i)\b([a-f0-9]{64})\b");
            if (hashMatch.Success)
            {
                var hash = hashMatch.Groups[1].Value.ToLowerInvariant();
                var afterHash = line[(hashMatch.Index + hashMatch.Length)..].Trim();
                var path = afterHash.TrimStart('*', ' ', '\t');
                if (path.Length > 0)
                {
                    path = path.Replace('\\', '/').Trim().TrimStart('*');
                    path = path[(path.LastIndexOf('/') + 1)..];
                    if (string.Equals(path, targetAssetName, StringComparison.OrdinalIgnoreCase))
                        return hash;
                }
                pendingPowerShellHash = hash;
                continue;
            }

            // Also accept Get-FileHash | Format-List output, where Hash and Path
            // are emitted on separate lines.
            if (pendingPowerShellHash is not null)
            {
                var pathMatch = Regex.Match(line, @"(?i)^Path\s*:\s*(.+?)\s*$");
                if (pathMatch.Success)
                {
                    var path = pathMatch.Groups[1].Value.Trim().Trim('"').Replace('\\', '/');
                    path = path[(path.LastIndexOf('/') + 1)..];
                    if (string.Equals(path, targetAssetName, StringComparison.OrdinalIgnoreCase))
                        return pendingPowerShellHash;
                    pendingPowerShellHash = null;
                }
            }
        }
        return null;
    }

    public async Task<string> DownloadAndVerifyUpdateAsync(
        UpdateInfo update, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(update.ChecksumsDownloadUrl))
            throw new InvalidDataException("The release does not provide SHA256SUMS.txt. An unverified update will not be installed.");

        var sums = await _httpClient.GetStringAsync(update.ChecksumsDownloadUrl, ct).ConfigureAwait(false);
        var expected = ParseExpectedSha256(sums, update.ExeAssetName);
        if (expected is null)
            throw new InvalidDataException($"No SHA-256 checksum was found for {update.ExeAssetName}.");

        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DEX", "Updates");
        Directory.CreateDirectory(directory);
        var temporaryPath = Path.Combine(directory, update.ExeAssetName + ".download");
        var finalPath = Path.Combine(directory, update.ExeAssetName);
        try
        {
            using var response = await _httpClient.GetAsync(update.ExeDownloadUrl,
                HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength ?? update.ExeSizeBytes;
            await using var input = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using (var output = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
            {
                var buffer = new byte[81920];
                long received = 0;
                while (true)
                {
                    var read = await input.ReadAsync(buffer, ct).ConfigureAwait(false);
                    if (read == 0) break;
                    await output.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    received += read;
                    if (total > 0) progress?.Report(Math.Clamp(received * 100d / total, 0d, 100d));
                }
                await output.FlushAsync(ct).ConfigureAwait(false);
            }

            byte[] actualBytes;
            await using (var verifyStream = File.OpenRead(temporaryPath))
            {
                actualBytes = await SHA256.HashDataAsync(verifyStream, ct).ConfigureAwait(false);
            }
            var actual = Convert.ToHexString(actualBytes).ToLowerInvariant();
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Update verification failed: SHA-256 checksum mismatch.");

            File.Move(temporaryPath, finalPath, overwrite: true);
            progress?.Report(100d);
            return finalPath;
        }
        catch
        {
            try { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); } catch { }
            throw;
        }
    }

    public static bool CanSelfReplaceCurrentExecutable(string? processPath)
    {
        if (string.IsNullOrWhiteSpace(processPath)) return false;
        var fileName = Path.GetFileName(processPath);
        if (fileName.Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("testhost.exe", StringComparison.OrdinalIgnoreCase))
            return false;
        var directory = Path.GetDirectoryName(Path.GetFullPath(processPath));
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) return false;
        var probe = Path.Combine(directory, $".dex-update-write-test-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(probe, "test");
            File.Delete(probe);
            return true;
        }
        catch
        {
            try { if (File.Exists(probe)) File.Delete(probe); } catch { }
            return false;
        }
    }

    public static string CreateAndLaunchSwapScript(string currentExePath, string verifiedNewExePath, int currentProcessId)
    {
        currentExePath = Path.GetFullPath(currentExePath);
        verifiedNewExePath = Path.GetFullPath(verifiedNewExePath);
        var scriptPath = Path.Combine(Path.GetTempPath(), $"dex-update-{Guid.NewGuid():N}.cmd");
        var oldPath = currentExePath + ".old";
        var script = $"""
@echo off
setlocal
set "PID={currentProcessId}"
set "TARGET={currentExePath}"
set "NEW={verifiedNewExePath}"
set "OLD={oldPath}"
for /L %%i in (1,1,30) do (
  tasklist /FI "PID eq %PID%" 2>NUL | find "%PID%" >NUL
  if errorlevel 1 goto process_exited
  timeout /t 1 /nobreak >NUL
)
:process_exited
for /L %%i in (1,1,10) do (
  if exist "%OLD%" del /f /q "%OLD%" >NUL 2>&1
  move /y "%TARGET%" "%OLD%" >NUL 2>&1
  if exist "%OLD%" goto old_moved
  timeout /t 1 /nobreak >NUL
)
goto cleanup
:old_moved
move /y "%NEW%" "%TARGET%" >NUL 2>&1
if not exist "%TARGET%" (
  move /y "%OLD%" "%TARGET%" >NUL 2>&1
  goto cleanup
)
start "" "%TARGET%"
timeout /t 2 /nobreak >NUL
del /f /q "%OLD%" >NUL 2>&1
:cleanup
del /f /q "%~f0" >NUL 2>&1
""";
        File.WriteAllText(scriptPath, script);
        Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/C \"{scriptPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        });
        return scriptPath;
    }
}
