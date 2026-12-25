using ClosedXML.Excel;
using Kith.Models;
using Kith.Services;

namespace Kith.Tests;

public sealed class ExcelServiceTests : IDisposable
{
    private readonly string _directory;
    private readonly ExcelService _service = new();

    public ExcelServiceTests()
    {
        _directory = Path.Combine(
            Path.GetTempPath(),
            "Kith.Tests",
            Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(_directory);
    }

    [Fact]
    public void EnsureDatabaseExists_CreatesLoadableEmptyWorkbook()
    {
        var path = Path.Combine(_directory, "Empty.xlsx");

        _service.EnsureDatabaseExists(path);

        Assert.True(File.Exists(path));
        Assert.Empty(_service.LoadContacts(path));

        using var workbook = new XLWorkbook(path);
        var sheet = workbook.Worksheet(ExcelService.SheetName);
        Assert.Equal("ID", sheet.Cell(1, 1).GetString());
        Assert.Equal("FullName", sheet.Cell(1, 2).GetString());
        Assert.Equal("LastUpdated", sheet.Cell(1, 10).GetString());
        Assert.Equal("PhotoBase64", sheet.Cell(1, 11).GetString());
        Assert.True(sheet.Column(11).IsHidden);
    }

    [Fact]
    public void SaveAll_ThenLoadContacts_PreservesEveryFieldAndPhoneText()
    {
        var path = Path.Combine(_directory, "RoundTrip.xlsx");
        var expected = new Contact
        {
            Id = "C-00123456",
            FullName = "Asha Sen",
            PhonePrimary = "+91 09876 543210",
            PhoneSecondary = "001234567890",
            Email = "asha@example.com",
            Category = "Client",
            Company = "Example & Co.",
            Address = "12 Park Street, Kolkata",
            Notes = "Call after 5 PM.",
            LastUpdated = new DateTime(2026, 12, 20, 14, 35, 42)
        };

        _service.SaveAll(path, [expected]);
        var actual = Assert.Single(_service.LoadContacts(path));

        AssertContactEqual(expected, actual);

        using var workbook = new XLWorkbook(path);
        var sheet = workbook.Worksheet(ExcelService.SheetName);
        Assert.Equal("+91 09876 543210", sheet.Cell(2, 3).GetString());
        Assert.Equal("001234567890", sheet.Cell(2, 4).GetString());
        Assert.Equal("@", sheet.Column(3).Style.NumberFormat.Format);
        Assert.Equal("@", sheet.Column(4).Style.NumberFormat.Format);
    }

    [Fact]
    public void LoadContacts_RepairsMissingAndDuplicateIds()
    {
        var path = Path.Combine(_directory, "Ids.xlsx");
        CreateWorkbook(path, sheet =>
        {
            WriteRow(sheet, 2, "DUPLICATE", "Asha One", "9000000001");
            WriteRow(sheet, 3, "DUPLICATE", "Asha Two", "9000000002");
            WriteRow(sheet, 4, null, "Asha Three", "9000000003");
        });

        var contacts = _service.LoadContacts(path);

        Assert.Equal(3, contacts.Count);
        Assert.Equal("DUPLICATE", contacts.Single(c => c.FullName == "Asha One").Id);

        var repairedIds = contacts
            .Where(c => c.FullName != "Asha One")
            .Select(c => c.Id)
            .ToArray();

        Assert.All(repairedIds, id => Assert.StartsWith("C-", id));
        Assert.Equal(3, contacts.Select(c => c.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.DoesNotContain(repairedIds, id => id == "DUPLICATE");
    }

    [Fact]
    public void LoadContacts_SkipsBlankRowsAndRowsWithoutContactIdentityFields()
    {
        var path = Path.Combine(_directory, "BlankRows.xlsx");
        CreateWorkbook(path, sheet =>
        {
            WriteRow(sheet, 2, "ID-1", "Asha Sen", "9000000001");
            // Row 3 is intentionally blank.
            WriteRow(sheet, 4, "ID-2", "Riya Das", "9000000002");
            sheet.Cell(5, 8).Value = "Address without a name, phone or email";
        });

        var contacts = _service.LoadContacts(path);

        Assert.Equal(2, contacts.Count);
        Assert.Equal(new[] { "Asha Sen", "Riya Das" }, contacts.Select(c => c.FullName));
    }

    [Fact]
    public void SaveAll_SecondSaveCreatesBackupContainingPreviousWorkbook()
    {
        var path = Path.Combine(_directory, "Backup.xlsx");
        var first = new Contact { Id = "1", FullName = "First Version" };
        var second = new Contact { Id = "2", FullName = "Second Version" };

        _service.SaveAll(path, [first]);
        var returnedBackupPath = _service.SaveAll(path, [second]);

        var expectedBackupPath = Path.Combine(_directory, "Backup.bak.xlsx");
        Assert.Equal(expectedBackupPath, returnedBackupPath);
        Assert.True(File.Exists(expectedBackupPath));
        Assert.Equal("First Version", Assert.Single(_service.LoadContacts(expectedBackupPath)).FullName);
        Assert.Equal("Second Version", Assert.Single(_service.LoadContacts(path)).FullName);
    }

    [Fact]
    public void LoadContacts_WhenFileIsExclusivelyLocked_ThrowsCleanIOException()
    {
        var path = Path.Combine(_directory, "Locked.xlsx");
        _service.SaveAll(path, [new Contact { Id = "1", FullName = "Locked Contact" }]);

        using var exclusiveLock = new FileStream(
            path,
            FileMode.Open,
            FileAccess.ReadWrite,
            FileShare.None);

        var exception = Assert.Throws<IOException>(() => _service.LoadContacts(path));
        Assert.Contains("Unable to read the Excel file", exception.Message);
    }

    [Fact]
    public void SaveAll_StoresPhotoBase64InHiddenTextColumnAndLoadsItBack()
    {
        var path = Path.Combine(_directory, "Photo.xlsx");
        var photo = Convert.ToBase64String(Enumerable.Range(0, 256).Select(i => (byte)i).ToArray());
        var contact = new Contact
        {
            Id = "PHOTO-1",
            FullName = "Photo Person",
            PhotoBase64 = photo
        };

        _service.SaveAll(path, [contact]);

        var loaded = Assert.Single(_service.LoadContacts(path));
        Assert.Equal(photo, loaded.PhotoBase64);

        using var workbook = new XLWorkbook(path);
        var sheet = workbook.Worksheet(ExcelService.SheetName);
        Assert.Equal("PhotoBase64", sheet.Cell(1, 11).GetString());
        Assert.Equal(photo, sheet.Cell(2, 11).GetString());
        Assert.True(sheet.Column(11).IsHidden);
        Assert.Equal("@", sheet.Column(11).Style.NumberFormat.Format);
        Assert.False(sheet.Column(11).Style.Alignment.WrapText);
        Assert.Equal(14d, sheet.Column(11).Width, precision: 0);
    }

    [Fact]
    public void LoadContacts_LegacyWorkbookWithoutPhotoColumnLoadsEmptyPhoto()
    {
        var path = Path.Combine(_directory, "LegacyNoPhoto.xlsx");
        using (var workbook = new XLWorkbook())
        {
            var sheet = workbook.Worksheets.Add(ExcelService.SheetName);
            var legacyHeaders = new[]
            {
                "ID", "FullName", "PhonePrimary", "PhoneSecondary", "Email",
                "Category", "Company", "Address", "Notes", "LastUpdated"
            };

            for (var column = 0; column < legacyHeaders.Length; column++)
                sheet.Cell(1, column + 1).Value = legacyHeaders[column];

            WriteRow(sheet, 2, "LEGACY-1", "Legacy Person", "9000000001");
            workbook.SaveAs(path);
        }

        var contact = Assert.Single(_service.LoadContacts(path));
        Assert.Equal(string.Empty, contact.PhotoBase64);
        Assert.False(contact.HasPhoto);
    }

    [Fact]
    public void SaveAll_RejectsPhotoAboveExcelCellTextLimitClearly()
    {
        var path = Path.Combine(_directory, "OversizedPhoto.xlsx");
        var contact = new Contact
        {
            FullName = "Oversized Person",
            PhotoBase64 = new string('A', 32_768)
        };

        var exception = Assert.Throws<InvalidOperationException>(
            () => _service.SaveAll(path, [contact]));

        Assert.Contains("profile photo", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private static void CreateWorkbook(string path, Action<IXLWorksheet> populate)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(ExcelService.SheetName);
        var headers = new[]
        {
            "ID", "FullName", "PhonePrimary", "PhoneSecondary", "Email",
            "Category", "Company", "Address", "Notes", "LastUpdated", "PhotoBase64"
        };

        for (var column = 0; column < headers.Length; column++)
            sheet.Cell(1, column + 1).Value = headers[column];

        populate(sheet);
        workbook.SaveAs(path);
    }

    private static void WriteRow(IXLWorksheet sheet, int row, string? id, string name, string phone)
    {
        if (id is not null)
            sheet.Cell(row, 1).Value = id;

        sheet.Cell(row, 2).Value = name;
        sheet.Cell(row, 3).Value = phone;
        sheet.Cell(row, 5).Value = $"{name.Replace(" ", ".").ToLowerInvariant()}@example.com";
    }

    private static void AssertContactEqual(Contact expected, Contact actual)
    {
        Assert.Equal(expected.Id, actual.Id);
        Assert.Equal(expected.FullName, actual.FullName);
        Assert.Equal(expected.PhonePrimary, actual.PhonePrimary);
        Assert.Equal(expected.PhoneSecondary, actual.PhoneSecondary);
        Assert.Equal(expected.Email, actual.Email);
        Assert.Equal(expected.Category, actual.Category);
        Assert.Equal(expected.Company, actual.Company);
        Assert.Equal(expected.Address, actual.Address);
        Assert.Equal(expected.Notes, actual.Notes);
        Assert.Equal(expected.LastUpdated, actual.LastUpdated);
        Assert.Equal(expected.PhotoBase64, actual.PhotoBase64);
    }
}