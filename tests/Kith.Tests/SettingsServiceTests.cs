using Kith.Services;

namespace Kith.Tests;

public sealed class SettingsServiceTests : IDisposable
{
    private readonly string _directory;
    private readonly string _settingsPath;
    private readonly string _defaultDatabasePath;
    private readonly string _legacySettingsPath;
    private readonly string _legacyDatabasePath;

    public SettingsServiceTests()
    {
        _directory = Path.Combine(
            Path.GetTempPath(),
            "Kith.Tests",
            Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(_directory);

        _settingsPath = Path.Combine(_directory, "Kith", "last_db.txt");
        _defaultDatabasePath = Path.Combine(
            _directory, "Kith", "Contacts.xlsx");
        _legacySettingsPath = Path.Combine(
            _directory, "LocalExcelContacts", "last_db.txt");
        _legacyDatabasePath = Path.Combine(
            _directory, "LocalExcelContacts", "Contacts.xlsx");
    }

    [Fact]
    public void SaveLastDatabasePath_ThenLoadLastDatabasePath_RoundTrips()
    {
        var service = CreateService();
        var selectedWorkbook = Path.Combine(
            _directory, "Selected", "MyContacts.xlsx");

        service.SaveLastDatabasePath(selectedWorkbook);

        Assert.True(File.Exists(_settingsPath));
        Assert.Equal(selectedWorkbook, service.LoadLastDatabasePath());
    }

    [Fact]
    public void LoadLastDatabasePath_WhenSettingsAreMissing_ReturnsKithDefault()
    {
        var service = CreateService();

        Assert.Equal(_defaultDatabasePath, service.LoadLastDatabasePath());
    }

    [Fact]
    public void LoadLastDatabasePath_WhenCurrentSettingIsCorrupt_FallsBackToLegacySetting()
    {
        Directory.CreateDirectory(_settingsPath);
        Directory.CreateDirectory(Path.GetDirectoryName(_legacySettingsPath)!);

        var legacyWorkbook = Path.Combine(
            _directory, "OldContacts.xlsx");
        File.WriteAllText(_legacySettingsPath, legacyWorkbook);

        var service = CreateService();

        Assert.Equal(legacyWorkbook, service.LoadLastDatabasePath());

        // The corrupt current setting does not block legacy fallback.
        // The legacy source remains untouched.
        Assert.True(Directory.Exists(_settingsPath));
        Assert.Equal(legacyWorkbook, File.ReadAllText(_legacySettingsPath));
    }

    [Fact]
    public void DefaultDatabasePath_WhenOnlyLegacyWorkbookExists_UsesLegacyWorkbook()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_legacyDatabasePath)!);
        File.WriteAllText(_legacyDatabasePath, "legacy workbook placeholder");

        var service = CreateService();

        Assert.Equal(_legacyDatabasePath, service.DefaultDatabasePath);
    }

    [Fact]
    public void LoadLastDatabasePath_WhenCurrentSettingIsBlank_UsesLegacyPreference()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
        Directory.CreateDirectory(Path.GetDirectoryName(_legacySettingsPath)!);

        File.WriteAllText(_settingsPath, "  ");
        var legacyWorkbook = Path.Combine(_directory, "Legacy.xlsx");
        File.WriteAllText(_legacySettingsPath, legacyWorkbook);

        var service = CreateService();

        Assert.Equal(legacyWorkbook, service.LoadLastDatabasePath());
        Assert.Equal(legacyWorkbook, File.ReadAllText(_settingsPath));
    }

    private SettingsService CreateService()
    {
        return new SettingsService(
            _settingsPath,
            _defaultDatabasePath,
            _legacySettingsPath,
            _legacyDatabasePath);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }
}
