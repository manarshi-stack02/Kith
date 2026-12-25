using System.IO;
using System.Text.Json;

namespace Kith.Services;

/// <summary>
/// Persists Kith application preferences independently of workbook storage.
/// Reads the previous text settings files for backwards compatibility.
/// </summary>
public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _settingsFilePath;
    private readonly string _defaultDatabasePath;
    private readonly string? _legacyDatabasePath;
    private readonly string[] _legacySettingsFilePaths;

    private string? _lastDatabasePath;
    private bool _minimizeToTrayOnClose = true;

    public SettingsService()
        : this(
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Kith",
                "settings.json"),
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "Kith",
                "Contacts.xlsx"),
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Kith",
                "last_db.txt"),
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "LocalExcelContacts",
                "Contacts.xlsx"),
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LocalExcelContacts",
                "last_db.txt"))
    {
    }

    /// <summary>
    /// Injectable paths allow settings tests to use isolated temporary folders.
    /// The third and fifth arguments are legacy text settings files.
    /// </summary>
    public SettingsService(
        string settingsFilePath,
        string defaultDatabasePath,
        string? legacySettingsFilePath = null,
        string? legacyDatabasePath = null,
        string? olderLegacySettingsFilePath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsFilePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultDatabasePath);

        _settingsFilePath = Path.GetFullPath(settingsFilePath);
        _defaultDatabasePath = Path.GetFullPath(defaultDatabasePath);
        _legacyDatabasePath = string.IsNullOrWhiteSpace(legacyDatabasePath)
            ? null
            : Path.GetFullPath(legacyDatabasePath);

        _legacySettingsFilePaths = new[]
            {
                legacySettingsFilePath,
                olderLegacySettingsFilePath
            }
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => Path.GetFullPath(path!))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        LoadSettings();
    }

    public string SettingsFilePath => _settingsFilePath;

    public string DefaultDatabasePath =>
        !File.Exists(_defaultDatabasePath) &&
        !string.IsNullOrWhiteSpace(_legacyDatabasePath) &&
        File.Exists(_legacyDatabasePath)
            ? _legacyDatabasePath
            : _defaultDatabasePath;

    public bool MinimizeToTrayOnClose
    {
        get => _minimizeToTrayOnClose;
        set
        {
            if (_minimizeToTrayOnClose == value)
                return;

            _minimizeToTrayOnClose = value;
            SaveSettings();
        }
    }

    public string LoadLastDatabasePath()
    {
        if (!string.IsNullOrWhiteSpace(_lastDatabasePath))
            return _lastDatabasePath;

        foreach (var legacySettingsPath in _legacySettingsFilePaths)
        {
            var legacyPath = TryReadLegacyPath(legacySettingsPath);

            if (string.IsNullOrWhiteSpace(legacyPath))
                continue;

            _lastDatabasePath = legacyPath;
            SaveSettings();
            return legacyPath;
        }

        return DefaultDatabasePath;
    }

    public void SaveLastDatabasePath(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        _lastDatabasePath = filePath;
        SaveSettings();
    }

    public void SaveSettings()
    {
        var directory = Path.GetDirectoryName(_settingsFilePath);

        if (string.IsNullOrWhiteSpace(directory))
            return;

        var temporaryPath = _settingsFilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            Directory.CreateDirectory(directory);

            var document = new SettingsDocument
            {
                LastDatabasePath = _lastDatabasePath,
                MinimizeToTrayOnClose = _minimizeToTrayOnClose
            };

            File.WriteAllText(
                temporaryPath,
                JsonSerializer.Serialize(document, JsonOptions));

            File.Move(temporaryPath, _settingsFilePath, overwrite: true);
        }
        catch
        {
            // Settings are non-critical. Keep the in-memory values if a write fails.
        }
        finally
        {
            try
            {
                if (File.Exists(temporaryPath))
                    File.Delete(temporaryPath);
            }
            catch
            {
                // Ignore temporary settings-file cleanup failures.
            }
        }
    }

    private void LoadSettings()
    {
        if (File.Exists(_settingsFilePath))
        {
            try
            {
                var document = JsonSerializer.Deserialize<SettingsDocument>(
                    File.ReadAllText(_settingsFilePath));

                if (document is not null)
                {
                    _lastDatabasePath = string.IsNullOrWhiteSpace(document.LastDatabasePath)
                        ? null
                        : document.LastDatabasePath.Trim();

                    _minimizeToTrayOnClose = document.MinimizeToTrayOnClose;
                    return;
                }
            }
            catch
            {
                // Fall through to the legacy text preference files.
            }
        }

        _minimizeToTrayOnClose = true;

        foreach (var legacySettingsPath in _legacySettingsFilePaths)
        {
            var legacyPath = TryReadLegacyPath(legacySettingsPath);

            if (string.IsNullOrWhiteSpace(legacyPath))
                continue;

            _lastDatabasePath = legacyPath;
            SaveSettings();
            return;
        }
    }

    private static string? TryReadLegacyPath(string path)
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
            return null;
        }
    }

    private sealed class SettingsDocument
    {
        public SettingsDocument()
        {
        }

        public string? LastDatabasePath { get; set; }

        public bool MinimizeToTrayOnClose { get; set; } = true;
    }
}
