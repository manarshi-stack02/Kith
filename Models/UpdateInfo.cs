namespace Kith.Models;

public sealed record UpdateInfo(
    string CurrentVersion,
    string LatestVersion,
    string TagName,
    string ReleaseNotesUrl,
    string ReleaseTitle,
    string ExeDownloadUrl,
    string ExeAssetName,
    string? ChecksumsDownloadUrl,
    long ExeSizeBytes);

public sealed record UpdateCheckResult(
    bool IsUpdateAvailable,
    UpdateInfo? Update,
    string StatusMessage,
    bool IsError = false);
