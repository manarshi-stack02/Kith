using System.IO;
using System.Text.Json;
using Kith.Models;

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
    private AppTheme _theme = AppTheme.WarmPaper;
    private List<string> _customCategories = [];
    private string _defaultIsdIso2 = "IN";
    private ContactShareFormat _lastShareFormat = ContactShareFormat.FormattedCard;
    private bool _autoCheckForUpdates = true;
    private string _updateRepository = "manarshi-stack02/Kith";
    private string _skippedUpdateVersion = string.Empty;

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

    public bool AutoCheckForUpdates
    {
        get => _autoCheckForUpdates;
        set { if (_autoCheckForUpdates == value) return; _autoCheckForUpdates = value; SaveSettings(); }
    }

    public string UpdateRepository
    {
        get => _updateRepository;
        set
        {
            var candidate = (value ?? string.Empty).Trim();
            if (!System.Text.RegularExpressions.Regex.IsMatch(candidate, @"^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$"))
                candidate = "manarshi-stack02/Kith";
            if (string.Equals(_updateRepository, candidate, StringComparison.Ordinal)) return;
            _updateRepository = candidate;
            SaveSettings();
        }
    }

    public string SkippedUpdateVersion
    {
        get => _skippedUpdateVersion;
        set
        {
            var candidate = (value ?? string.Empty).Trim();
            if (string.Equals(_skippedUpdateVersion, candidate, StringComparison.Ordinal)) return;
            _skippedUpdateVersion = candidate;
            SaveSettings();
        }
    }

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

    public IReadOnlyList<string> CustomCategories => _customCategories.ToArray();

    public string DefaultIsdIso2
    {
        get => _defaultIsdIso2;
        set
        {
            var normalized = NormalizeIso2(value);
            if (_defaultIsdIso2 == normalized)
                return;

            _defaultIsdIso2 = normalized;
            SaveSettings();
        }
    }

    public bool AddCustomCategory(string? name)
    {
        var normalized = CategoryCatalogService.NormalizeCategoryName(name);
        if (!CategoryCatalogService.IsValidCustomCategoryName(normalized) ||
            CategoryCatalogService.IsBuiltIn(normalized) ||
            _customCategories.Contains(normalized, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        _customCategories.Add(normalized);
        _customCategories = _customCategories
            .OrderBy(category => category, StringComparer.OrdinalIgnoreCase)
            .ToList();
        SaveSettings();
        return true;
    }

    public bool RemoveCustomCategory(string? name)
    {
        var normalized = CategoryCatalogService.NormalizeCategoryName(name);
        if (normalized.Length == 0)
            return false;

        var removed = _customCategories.RemoveAll(category =>
            string.Equals(category, normalized, StringComparison.OrdinalIgnoreCase)) > 0;

        if (removed)
            SaveSettings();

        return removed;
    }

    private static string NormalizeIso2(string? iso2) =>
        !string.IsNullOrWhiteSpace(iso2) &&
        iso2.Trim().Length == 2 &&
        iso2.Trim().All(char.IsAsciiLetter)
            ? iso2.Trim().ToUpperInvariant()
            : "IN";

    public ContactShareFormat LastShareFormat
    {
        get => _lastShareFormat;
        set
        {
            if (!Enum.IsDefined(value))
                value = ContactShareFormat.FormattedCard;

            if (_lastShareFormat == value)
                return;

            _lastShareFormat = value;
            SaveSettings();
        }
    }

    public AppTheme Theme
    {
        get => _theme;
        set
        {
            if (!Enum.IsDefined(value))
                value = AppTheme.WarmPaper;
            if (_theme == value)
                return;
            _theme = value;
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
                MinimizeToTrayOnClose = _minimizeToTrayOnClose,
                Theme = _theme.ToString(),
                CustomCategories = _customCategories.ToList(),
                DefaultIsdIso2 = _defaultIsdIso2,
                LastShareFormat = _lastShareFormat.ToString(),
                AutoCheckForUpdates = _autoCheckForUpdates,
                UpdateRepository = _updateRepository,
                SkippedUpdateVersion = _skippedUpdateVersion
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
                    _theme = Enum.TryParse<AppTheme>(document.Theme, ignoreCase: true, out var parsedTheme) &&
                             Enum.IsDefined(parsedTheme)
                        ? parsedTheme
                        : AppTheme.WarmPaper;
                    _customCategories = new CategoryCatalogService()
                        .CleanCustomCategories(document.CustomCategories)
                        .ToList();
                    _defaultIsdIso2 = NormalizeIso2(document.DefaultIsdIso2);
                    _autoCheckForUpdates = document.AutoCheckForUpdates;
                    _updateRepository = System.Text.RegularExpressions.Regex.IsMatch(
                        document.UpdateRepository ?? string.Empty,
                        @"^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$")
                            ? document.UpdateRepository!.Trim()
                            : "manarshi-stack02/Kith";
                    _skippedUpdateVersion = document.SkippedUpdateVersion?.Trim() ?? string.Empty;
                    _lastShareFormat = Enum.TryParse<ContactShareFormat>(
                        document.LastShareFormat,
                        ignoreCase: true,
                        out var lastShareFormat) &&
                        Enum.IsDefined(lastShareFormat)
                            ? lastShareFormat
                            : ContactShareFormat.FormattedCard;
                    return;
                }
            }
            catch
            {
                // Fall through to the legacy text preference files.
            }
        }

        _minimizeToTrayOnClose = true;
        _theme = AppTheme.WarmPaper;
        _customCategories = [];
        _defaultIsdIso2 = "IN";
        _lastShareFormat = ContactShareFormat.FormattedCard;
        _autoCheckForUpdates = true;
        _updateRepository = "manarshi-stack02/Kith";
        _skippedUpdateVersion = string.Empty;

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
        public string? LastDatabasePath { get; set; }

        public bool MinimizeToTrayOnClose { get; set; } = true;

        public string? Theme { get; set; } = nameof(AppTheme.WarmPaper);

        public List<string>? CustomCategories { get; set; } = [];

        public string? DefaultIsdIso2 { get; set; } = "IN";

        public string? LastShareFormat { get; set; } = nameof(ContactShareFormat.FormattedCard);

        public bool AutoCheckForUpdates { get; set; } = true;
        public string? UpdateRepository { get; set; } = "manarshi-stack02/Kith";
        public string? SkippedUpdateVersion { get; set; } = string.Empty;
    }
}
