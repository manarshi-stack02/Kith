using System.Text.Json;
using Dex.Services;
using Dex.Models;

namespace Dex.Tests;

public sealed class SettingsServiceTests : IDisposable
{
    private readonly string _directory;
    private readonly string _settingsPath;
    private readonly string _defaultDatabasePath;
    private readonly string _legacySettingsPath;
    private readonly string _legacyDatabasePath;
    private readonly string _legacyJsonSettingsPath;

    public SettingsServiceTests()
    {
        _directory = Path.Combine(
            Path.GetTempPath(),
            "Dex.Tests",
            Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(_directory);

        _settingsPath = Path.Combine(_directory, "DEX", "settings.json");
        _defaultDatabasePath = Path.Combine(
            _directory, "DEX", "Contacts.xlsx");
        _legacySettingsPath = Path.Combine(
            _directory, "LocalExcelContacts", "last_db.txt");
        _legacyDatabasePath = Path.Combine(
            _directory, "LocalExcelContacts", "Contacts.xlsx");
        _legacyJsonSettingsPath = Path.Combine(
            _directory, "Kith", "settings.json");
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
    public void LoadLastDatabasePath_WhenSettingsAreMissing_ReturnsDexDefault()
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


    [Fact]
    public void CustomCategories_AddDeduplicatePersistAndRemoveCaseInsensitively()
    {
        var service = CreateService();

        Assert.True(service.AddCustomCategory("  Property   Client  "));
        Assert.False(service.AddCustomCategory("property client"));
        Assert.False(service.AddCustomCategory("Client"));
        Assert.False(service.AddCustomCategory("   "));

        var reloaded = CreateService();
        Assert.Equal(new[] { "Property Client" }, reloaded.CustomCategories);

        Assert.True(reloaded.RemoveCustomCategory("PROPERTY CLIENT"));
        Assert.False(reloaded.RemoveCustomCategory("Property Client"));

        var afterRemoval = CreateService();
        Assert.Empty(afterRemoval.CustomCategories);
    }

    [Fact]
    public void DefaultIsdIso2_DefaultsToIndiaAndPersistsSelection()
    {
        var service = CreateService();
        Assert.Equal("IN", service.DefaultIsdIso2);

        service.DefaultIsdIso2 = "us";

        var reloaded = CreateService();
        Assert.Equal("US", reloaded.DefaultIsdIso2);

        using var settings = JsonDocument.Parse(File.ReadAllText(_settingsPath));
        Assert.Equal(
            "US",
            settings.RootElement.GetProperty("DefaultIsdIso2").GetString());
    }

    [Fact]
    public void DefaultIsdIso2_RejectsMalformedValuesAndFallsBackToIndia()
    {
        var service = CreateService();
        service.DefaultIsdIso2 = "USA";
        Assert.Equal("IN", service.DefaultIsdIso2);

        service.DefaultIsdIso2 = "!";
        Assert.Equal("IN", service.DefaultIsdIso2);
    }


    [Theory]
    [InlineData(ContactShareFormat.FormattedCard)]
    [InlineData(ContactShareFormat.NameAndPhone)]
    [InlineData(ContactShareFormat.CompactOneLiner)]
    [InlineData(ContactShareFormat.FullDetails)]
    public void LastShareFormat_RoundTripsThroughSettingsJson(ContactShareFormat format)
    {
        var service = CreateService();
        service.LastShareFormat = format;
        // FormattedCard is the default, so assigning it need not trigger a
        // settings write. Explicitly persist the document before inspecting JSON.
        service.SaveSettings();

        var reloaded = CreateService();
        Assert.Equal(format, reloaded.LastShareFormat);

        using var settings = JsonDocument.Parse(File.ReadAllText(_settingsPath));
        Assert.Equal(format.ToString(),
            settings.RootElement.GetProperty("LastShareFormat").GetString());
    }

    [Fact]
    public void LastShareFormat_DefaultsAndFallsBackToFormattedCard()
    {
        var service = CreateService();
        Assert.Equal(ContactShareFormat.FormattedCard, service.LastShareFormat);

        Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
        File.WriteAllText(
            _settingsPath,
            """{"LastShareFormat":"NotAFormat","Theme":"WarmPaper"}""");

        var reloaded = CreateService();
        Assert.Equal(ContactShareFormat.FormattedCard, reloaded.LastShareFormat);
    }


    [Fact]
    public void UpdatePreferences_DefaultAndRoundTripPersistence()
    {
        var service = CreateService();
        Assert.True(service.AutoCheckForUpdates);
        Assert.Equal("manarshi-stack02/DEX", service.UpdateRepository);
        Assert.Equal(string.Empty, service.SkippedUpdateVersion);

        service.AutoCheckForUpdates = false;
        service.UpdateRepository = "example/custom-releases";
        service.SkippedUpdateVersion = "1.2.3";

        var reloaded = CreateService();
        Assert.False(reloaded.AutoCheckForUpdates);
        Assert.Equal("example/custom-releases", reloaded.UpdateRepository);
        Assert.Equal("1.2.3", reloaded.SkippedUpdateVersion);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-repository")]
    [InlineData("owner/repo/extra")]
    public void UpdateRepository_InvalidValuesFallBackToDefault(string repository)
    {
        var service = CreateService();
        service.UpdateRepository = repository;
        Assert.Equal("manarshi-stack02/DEX", service.UpdateRepository);
    }

    [Fact]
    public void LegacySettingsJson_MigratesOnceAndPreservesUserPreferences()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_legacyJsonSettingsPath)!);
        var legacyWorkbook = Path.Combine(_directory, "Legacy", "Contacts.xlsx");
        var legacyRepository = $"manarshi-stack02/{Path.GetFileName(Path.GetDirectoryName(_legacyJsonSettingsPath))}";
        var legacyDocument = new
        {
            LastDatabasePath = legacyWorkbook,
            MinimizeToTrayOnClose = false,
            Theme = AppTheme.ObsidianCopper.ToString(),
            CustomCategories = new[] { "Property Client", "Referral" },
            DefaultIsdIso2 = "GB",
            LastShareFormat = ContactShareFormat.FullDetails.ToString(),
            AutoCheckForUpdates = false,
            UpdateRepository = legacyRepository,
            SkippedUpdateVersion = "1.2.3"
        };
        var legacyJson = JsonSerializer.Serialize(legacyDocument);
        File.WriteAllText(_legacyJsonSettingsPath, legacyJson);

        var service = CreateService();

        Assert.True(File.Exists(_settingsPath));
        Assert.Equal(legacyJson, File.ReadAllText(_legacyJsonSettingsPath));
        Assert.Equal(legacyWorkbook, service.LoadLastDatabasePath());
        Assert.False(service.MinimizeToTrayOnClose);
        Assert.Equal(AppTheme.ObsidianCopper, service.Theme);
        Assert.Equal(new[] { "Property Client", "Referral" }, service.CustomCategories);
        Assert.Equal("GB", service.DefaultIsdIso2);
        Assert.Equal(ContactShareFormat.FullDetails, service.LastShareFormat);
        Assert.False(service.AutoCheckForUpdates);
        Assert.Equal("manarshi-stack02/DEX", service.UpdateRepository);
        Assert.Equal("1.2.3", service.SkippedUpdateVersion);

        using var migratedJson = JsonDocument.Parse(File.ReadAllText(_settingsPath));
        Assert.Equal(
            "manarshi-stack02/DEX",
            migratedJson.RootElement.GetProperty("UpdateRepository").GetString());
    }

    [Fact]
    public void LegacySettingsJson_DoesNotOverwriteExistingDexSettings()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
        Directory.CreateDirectory(Path.GetDirectoryName(_legacyJsonSettingsPath)!);

        var currentWorkbook = Path.Combine(_directory, "Current", "Contacts.xlsx");
        var currentDocument = new
        {
            LastDatabasePath = currentWorkbook,
            MinimizeToTrayOnClose = false,
            Theme = AppTheme.EspressoDark.ToString(),
            CustomCategories = new[] { "Current Category" },
            DefaultIsdIso2 = "US",
            LastShareFormat = ContactShareFormat.NameAndPhone.ToString(),
            AutoCheckForUpdates = false,
            UpdateRepository = "example/current-release",
            SkippedUpdateVersion = "2.0.0"
        };
        var currentJson = JsonSerializer.Serialize(currentDocument);
        File.WriteAllText(_settingsPath, currentJson);
        File.WriteAllText(_legacyJsonSettingsPath, """{"LastDatabasePath":"legacy.xlsx","Theme":"WarmPaper"}""");

        var service = CreateService();

        Assert.Equal(currentJson, File.ReadAllText(_settingsPath));
        Assert.Equal(currentWorkbook, service.LoadLastDatabasePath());
        Assert.Equal(AppTheme.EspressoDark, service.Theme);
        Assert.Equal("example/current-release", service.UpdateRepository);
        Assert.Equal("Current Category", Assert.Single(service.CustomCategories));
    }

    private SettingsService CreateService()
    {
        return new SettingsService(
            _settingsPath,
            _defaultDatabasePath,
            _legacySettingsPath,
            _legacyDatabasePath,
            legacyJsonSettingsFilePath: _legacyJsonSettingsPath);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }
}
