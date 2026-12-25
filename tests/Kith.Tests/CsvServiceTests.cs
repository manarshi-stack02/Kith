using System.Text;
using Kith.Models;
using Kith.Services;

namespace Kith.Tests;

public sealed class CsvServiceTests : IDisposable
{
    private readonly string _directory;
    private readonly CsvService _service = new();

    public CsvServiceTests()
    {
        _directory = Path.Combine(
            Path.GetTempPath(),
            "Kith.Tests",
            Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(_directory);
    }

    [Fact]
    public void ExportThenImport_RoundTripsCommasQuotesAndMultilineFields()
    {
        var path = Path.Combine(_directory, "Complex.csv");
        var expected = new Contact
        {
            Id = "C-12345678",
            FullName = "Asha, \"Anu\" Sen",
            PhonePrimary = "+91 09876 543210",
            PhoneSecondary = "001234567890",
            Email = "asha@example.com",
            Category = "Client, Priority",
            Company = "\"Example\", Limited",
            Address = "Suite 3, 12 Park Street\r\nKolkata",
            Notes = "First line\r\nSecond line with a \"quoted phrase\".",
            LastUpdated = new DateTime(2026, 12, 20, 14, 35, 42)
        };

        _service.ExportContacts(path, [expected]);
        var actual = Assert.Single(_service.ReadContacts(path).Contacts);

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
    }

    [Fact]
    public void ExportContacts_WritesUtf8BomAndImportReadsNonAsciiText()
    {
        var path = Path.Combine(_directory, "Utf8.csv");
        var expected = new Contact
        {
            Id = "UTF8-1",
            FullName = "Jos\u00E9 \u00C1lvarez \u2014 \u0995\u09B2\u0995\u09BE\u09A4\u09BE",
            PhonePrimary = "9876543210"
        };

        _service.ExportContacts(path, [expected]);
        var bytes = File.ReadAllBytes(path);

        Assert.True(bytes.Length >= 3);
        Assert.Equal(0xEF, bytes[0]);
        Assert.Equal(0xBB, bytes[1]);
        Assert.Equal(0xBF, bytes[2]);

        var actual = Assert.Single(_service.ReadContacts(path).Contacts);
        Assert.Equal(expected.FullName, actual.FullName);
    }

    [Fact]
    public void ReadContacts_ImportsUtf8WithoutBom()
    {
        var path = Path.Combine(_directory, "Utf8WithoutBom.csv");
        var csv = "Name,Email\r\n" +
                  "\u00E9lodie \u00C1lvarez \u2014 \u0995\u09B2\u0995\u09BE\u09A4\u09BE,elodie@example.com\r\n";

        File.WriteAllText(
            path,
            csv,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        var contact = Assert.Single(_service.ReadContacts(path).Contacts);

        Assert.Equal(
            "\u00E9lodie \u00C1lvarez \u2014 \u0995\u09B2\u0995\u09BE\u09A4\u09BE",
            contact.FullName);
        Assert.Equal("elodie@example.com", contact.Email);
    }

    [Fact]
    public void ReadContacts_MapsSupportedHeaderAliases()
    {
        var path = Path.Combine(_directory, "Aliases.csv");
        File.WriteAllText(
            path,
            "Contact Name,Mobile Number,Alternate Phone,Email Address,Type,Organization,Full Address,Remarks,Modified At\r\n" +
            "Riya Das,09876543210,0011223344,riya@example.com,Vendor,Example Ltd,12 Park Street,Call tomorrow,2026-12-20 14:35:42\r\n",
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        var result = _service.ReadContacts(path);
        var contact = Assert.Single(result.Contacts);

        Assert.Equal("Riya Das", contact.FullName);
        Assert.Equal("09876543210", contact.PhonePrimary);
        Assert.Equal("0011223344", contact.PhoneSecondary);
        Assert.Equal("riya@example.com", contact.Email);
        Assert.Equal("Vendor", contact.Category);
        Assert.Equal("Example Ltd", contact.Company);
        Assert.Equal("12 Park Street", contact.Address);
        Assert.Equal("Call tomorrow", contact.Notes);
        Assert.Contains("FullName", result.MappedColumns);
        Assert.Contains("PhonePrimary", result.MappedColumns);
        Assert.Contains("PhoneSecondary", result.MappedColumns);
        Assert.Contains("LastUpdated", result.MappedColumns);
        Assert.Empty(result.UnrecognizedHeaders);
    }

    [Fact]
    public void ReadContacts_ReportsBlankAndInvalidRowsInCsvImportResult()
    {
        var path = Path.Combine(_directory, "Rows.csv");
        File.WriteAllText(
            path,
            "Name,Phone,Email\r\n" +
            "\r\n" +
            ",1234567890,missing-name@example.com\r\n" +
            "Valid Person,9876543210,valid@example.com\r\n");

        var result = _service.ReadContacts(path);

        Assert.Equal(3, result.DataRows);
        Assert.Equal(1, result.SkippedBlankRows);
        Assert.Equal(1, result.SkippedInvalidRows);
        Assert.Equal("Valid Person", Assert.Single(result.Contacts).FullName);
    }

    [Fact]
    public void ReadContacts_HeaderOnlyFileReturnsEmptyResultWithoutErrors()
    {
        var path = Path.Combine(_directory, "HeaderOnly.csv");
        File.WriteAllText(path, "Name,Phone,Email\r\n");

        var result = _service.ReadContacts(path);

        Assert.Empty(result.Contacts);
        Assert.Equal(0, result.DataRows);
        Assert.Equal(0, result.SkippedBlankRows);
        Assert.Equal(0, result.SkippedInvalidRows);
    }

    [Fact]
    public void ReadContacts_EmptyFileThrowsInvalidDataException()
    {
        var path = Path.Combine(_directory, "Empty.csv");
        File.WriteAllText(path, string.Empty);

        var exception = Assert.Throws<InvalidDataException>(() => _service.ReadContacts(path));
        Assert.Contains("CSV file is empty", exception.Message);
    }

    [Fact]
    public void ReadContacts_UnclosedQuotedFieldThrowsInvalidDataException()
    {
        var path = Path.Combine(_directory, "Malformed.csv");
        File.WriteAllText(path, "Name,Phone\r\n\"Unclosed,1234567890");

        var exception = Assert.Throws<InvalidDataException>(() => _service.ReadContacts(path));
        Assert.Contains("unclosed quoted field", exception.Message);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }
}