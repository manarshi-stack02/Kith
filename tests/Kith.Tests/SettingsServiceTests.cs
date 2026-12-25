using System.Text.Json;
using Kith.Services;
using Kith.Models;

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

        _settingsPath = Path.Combine(_directory, "Kith", "settings.json");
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
        service.MinimizeToTrayOnClose = false;

        Assert.True(File.Exists(_settingsPath));

        var reloadedService = CreateService();
        Assert.Equal(selectedWorkbook, reloadedService.LoadLastDatabasePath());
        Assert.False(reloadedService.MinimizeToTrayOnClose);
    }

    [Theory]
    [InlineData(AppTheme.WarmPaper)]
    [InlineData(AppTheme.EspressoDark)]
    [InlineData(AppTheme.ObsidianCopper)]
    public void Theme_RoundTripsThroughSettingsJson(AppTheme theme)
    {
        var service = CreateService();
        service.Theme = theme;
        var reloaded = CreateService();
        Assert.Equal(theme, reloaded.Theme);
    }

    [Fact]
    public void Theme_DefaultsToWarmPaper_WhenMissing()
    {
        var service = CreateService();
        Assert.Equal(AppTheme.WarmPaper, service.Theme);
    }

    [Fact]
    public void Theme_FallsBackToWarmPaper_WhenStoredValueIsUnknown()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
        File.WriteAllText(
            _settingsPath,
            """{"LastDatabasePath":null,"MinimizeToTrayOnClose":true,"Theme":"NotARealTheme"}""");
        var service = CreateService();
        Assert.Equal(AppTheme.WarmPaper, service.Theme);
    }

    [Fact]
    public void MinimizeToTrayOnClose_DefaultsToTrue()
    {
        var service = CreateService();

        Assert.True(service.MinimizeToTrayOnClose);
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
        Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
        Directory.CreateDirectory(Path.GetDirectoryName(_legacySettingsPath)!);

        var legacyWorkbook = Path.Combine(
            _directory, "OldContacts.xlsx");
        File.WriteAllText(_settingsPath, "{ invalid json");
        File.WriteAllText(_legacySettingsPath, legacyWorkbook);

        var service = CreateService();

        Assert.Equal(legacyWorkbook, service.LoadLastDatabasePath());

        // The corrupt current JSON is migrated from the legacy text file.
        Assert.True(File.Exists(_settingsPath));
        Assert.Equal(legacyWorkbook, File.ReadAllText(_legacySettingsPath));
        using var migratedSettings = JsonDocument.Parse(File.ReadAllText(_settingsPath));
        Assert.Equal(
            legacyWorkbook,
            migratedSettings.RootElement.GetProperty("LastDatabasePath").GetString());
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
        using var migratedSettings = JsonDocument.Parse(File.ReadAllText(_settingsPath));
        Assert.Equal(
            legacyWorkbook,
            migratedSettings.RootElement.GetProperty("LastDatabasePath").GetString());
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
