using System.IO;

namespace Kith.Services;

/// <summary>
/// Persists application preferences that should not be coupled to Excel workbook I/O.
/// Existing LocalExcelContacts settings and workbooks remain valid migration fallbacks.
/// </summary>
public sealed class SettingsService
{
    private readonly string _settingsFilePath;
    private readonly string _defaultDatabasePath;
    private readonly string? _legacySettingsFilePath;
    private readonly string? _legacyDatabasePath;

    public SettingsService()
        : this(
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Kith",
                "last_db.txt"),
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "Kith",
                "Contacts.xlsx"),
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LocalExcelContacts",
                "last_db.txt"),
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "LocalExcelContacts",
                "Contacts.xlsx"))
    {
    }

    /// <summary>
    /// Injectable paths make preference persistence testable without touching
    /// the user's real profile folders.
    /// </summary>
    public SettingsService(
        string settingsFilePath,
        string defaultDatabasePath,
        string? legacySettingsFilePath = null,
        string? legacyDatabasePath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsFilePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultDatabasePath);

        _settingsFilePath = Path.GetFullPath(settingsFilePath);
        _defaultDatabasePath = Path.GetFullPath(defaultDatabasePath);
        _legacySettingsFilePath = string.IsNullOrWhiteSpace(legacySettingsFilePath)
            ? null
            : Path.GetFullPath(legacySettingsFilePath);
        _legacyDatabasePath = string.IsNullOrWhiteSpace(legacyDatabasePath)
            ? null
            : Path.GetFullPath(legacyDatabasePath);
    }

    /// <summary>
    /// Uses the Kith database location for new installations. If the old
    /// LocalExcelContacts workbook exists and the Kith workbook does not,
    /// continue using the old workbook without moving or deleting it.
    /// </summary>
    public string DefaultDatabasePath =>
        !File.Exists(_defaultDatabasePath) &&
        !string.IsNullOrWhiteSpace(_legacyDatabasePath) &&
        File.Exists(_legacyDatabasePath)
            ? _legacyDatabasePath
            : _defaultDatabasePath;

    public string LoadLastDatabasePath()
    {
        var currentPath = TryReadPath(_settingsFilePath);

        if (!string.IsNullOrWhiteSpace(currentPath))
            return currentPath;

        // Read the previous application preference if the Kith preference is
        // missing, blank, or unreadable. The legacy file is never moved/deleted.
        var legacyPath = _legacySettingsFilePath is null
            ? null
            : TryReadPath(_legacySettingsFilePath);

        if (!string.IsNullOrWhiteSpace(legacyPath))
        {
            TryWriteCurrentPreference(legacyPath);
            return legacyPath;
        }

        return DefaultDatabasePath;
    }

    public void SaveLastDatabasePath(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        TryWriteCurrentPreference(filePath);
    }

    private static string? TryReadPath(string path)
    {
        try
        {
            if (!File.Exists(path))
                return null;

            var saved = File.ReadAllText(path).Trim();
            return string.IsNullOrWhiteSpace(saved) ? null : saved;
        }
        catch
        {
            // A missing, corrupt, or inaccessible preference is non-fatal.
            return null;
        }
    }

    private void TryWriteCurrentPreference(string filePath)
    {
        try
        {
            var directory = Path.GetDirectoryName(_settingsFilePath);

            if (!string.IsNullOrWhiteSpace(directory))
                Directory.CreateDirectory(directory);

            File.WriteAllText(_settingsFilePath, filePath);
        }
        catch
        {
            // Preference persistence is non-critical; keep the selected path in memory.
        }
    }
}
