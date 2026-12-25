using System.Text;
using Kith.Models;
using Kith.Services;

namespace Kith.Tests;

public sealed class VCardServiceTests
{
    private readonly VCardService _service = new();

    [Fact]
    public void SerializeAndParse_RoundTripsContactFields()
    {
        var expected = new Contact
        {
            Id = "C-12345678",
            FullName = "Asha, \"Anu\" Sen",
            PhonePrimary = "+91 98765 43210",
            PhoneSecondary = "001234567890",
            Email = "asha@example.com",
            Category = "Client, Priority",
            Company = "Example; Limited",
            Address = @"Suite 3, 12 Park Street\Floor 2; Kolkata",
            Notes = "First line" + Environment.NewLine + "Second line, with a note;",
            LastUpdated = new DateTime(2026, 12, 20, 14, 35, 42, DateTimeKind.Utc)
        };

        var serialized = _service.SerializeContact(expected);
        var actual = Assert.Single(_service.Parse(serialized).Contacts);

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
    public void SerializeContactsAndExportFile_RoundTripsMultipleContactsWithoutBom()
    {
        var contacts = new[]
        {
            new Contact { FullName = "First Person", PhonePrimary = "9876543210" },
            new Contact { FullName = "Second Person", Email = "second@example.com" }
        };

        var path = Path.Combine(Path.GetTempPath(), $"Kith-{Guid.NewGuid():N}.vcf");
        try
        {
            _service.ExportToFile(path, contacts);
            var bytes = File.ReadAllBytes(path);
            Assert.False(bytes.Length >= 3 &&
                bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);

            var result = _service.ImportFromFile(path);
            Assert.Equal(2, result.Contacts.Count);
            Assert.Equal(contacts[0].FullName, result.Contacts[0].FullName);
            Assert.Equal(contacts[1].Email, result.Contacts[1].Email);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public void Parse_UnfoldsLinesAndDecodesQuotedPrintableUtf8WithSoftBreaks()
    {
        const string card =
            "BEGIN:VCARD\r\n" +
            "VERSION:2.1\r\n" +
            "FN;CHARSET=UTF-8;ENCODING=QUOTED-PRINTABLE:=E0=A6=AE=\r\n" +
            "=E0=A6=BE=E0=A6=A8=E0=A6=B8=E0=A7=80\r\n" +
            "NOTE:Line one\r\n" +
            "  and line two\r\n" +
            "END:VCARD\r\n";

        var contact = Assert.Single(_service.Parse(card).Contacts);
        Assert.Equal("মানসী", contact.FullName);
        Assert.Equal("Line one and line two", contact.Notes);
    }

    [Fact]
    public void Parse_SupportsAppleGroupedPropertiesAndNOnlyFallback()
    {
        const string card =
            "BEGIN:VCARD\n" +
            "VERSION:3.0\n" +
            "N:Roy;Manarshi;Kumar;;\n" +
            "item1.TEL;type=CELL:+919876543210\n" +
            "item2.EMAIL;type=INTERNET:manarshi@example.com\n" +
            "END:VCARD";

        var contact = Assert.Single(_service.Parse(card).Contacts);
        Assert.Equal("Manarshi Kumar Roy", contact.FullName);
        Assert.Equal("+919876543210", contact.PhonePrimary);
        Assert.Equal("manarshi@example.com", contact.Email);
    }

    [Fact]
    public void Parse_MapsMultiplePhonesAndAppendsExtrasToNotes()
    {
        const string card =
            "BEGIN:VCARD\nFN:Phone Person\n" +
            "TEL;TYPE=CELL:1111111111\n" +
            "TEL;TYPE=HOME:2222222222\n" +
            "TEL;TYPE=WORK:3333333333\n" +
            "END:VCARD";

        var contact = Assert.Single(_service.Parse(card).Contacts);
        Assert.Equal("1111111111", contact.PhonePrimary);
        Assert.Equal("2222222222", contact.PhoneSecondary);
        Assert.Contains("3333333333", contact.Notes);
    }

    [Fact]
    public void Parse_UnescapesCommasSemicolonsBackslashesAndNewlines()
    {
        const string card =
            "BEGIN:VCARD\n" +
            "FN:Name\\, With\\; Escapes\\\\Here\n" +
            "ADR;TYPE=HOME:;;12 Main\\, Street\\; Floor 2;;;;\n" +
            "NOTE:First line\\nSecond line\n" +
            "END:VCARD";

        var contact = Assert.Single(_service.Parse(card).Contacts);
        Assert.Equal("Name, With; Escapes\\Here", contact.FullName);
        Assert.Equal("12 Main, Street; Floor 2", contact.Address);
        Assert.Equal("First line" + Environment.NewLine + "Second line", contact.Notes);
    }

    [Fact]
    public void BuildQrVCardPayload_StaysWithin750Utf8BytesWithLongNotes()
    {
        var contact = new Contact
        {
            FullName = "Asha Sen",
            PhonePrimary = "+919876543210",
            PhoneSecondary = "+911234567890",
            Email = "asha@example.com",
            Company = "Example Limited",
            Address = "12 Park Street, Kolkata",
            Notes = new string('N', 2500)
        };

        var payload = _service.BuildQrVCardPayload(contact);
        Assert.True(Encoding.UTF8.GetByteCount(payload) <= 750);
        Assert.Contains("FN:Asha Sen", payload);
        Assert.Contains("TEL;TYPE=CELL,VOICE:+919876543210", payload);
        Assert.Contains("TEL;TYPE=HOME,VOICE:+911234567890", payload);
        Assert.Contains("EMAIL;TYPE=INTERNET:asha@example.com", payload);
        Assert.Contains("ORG:Example Limited", payload);
        Assert.Contains("ADR;TYPE=HOME:", payload);
    }


    [Fact]
    public void SerializeAndParse_PreservesCompressedJpegPhoto()
    {
        var source = CreatePngBytes();
        var photoBase64 = new ProfilePhotoService().ProcessImageBytesToBase64(source);
        var expected = new Contact
        {
            FullName = "Photo Contact",
            PhonePrimary = "9876543210",
            PhotoBase64 = photoBase64
        };

        var serialized = _service.SerializeContact(expected);
        Assert.Contains("PHOTO;ENCODING=b;TYPE=JPEG:", serialized);

        var actual = Assert.Single(_service.Parse(serialized).Contacts);
        Assert.NotEmpty(actual.PhotoBase64);
        Assert.True(actual.HasPhoto);
        Assert.NotNull(new ProfilePhotoService().DecodeBase64ToImage(actual.PhotoBase64));
    }

    [Fact]
    public void BuildQrVCardPayload_NeverIncludesPhotoData()
    {
        var contact = new Contact
        {
            FullName = "QR Contact",
            PhonePrimary = "9876543210",
            PhotoBase64 = new string('A', 1000)
        };

        var payload = _service.BuildQrVCardPayload(contact);
        Assert.DoesNotContain("PHOTO", payload, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(contact.PhotoBase64, payload);
        Assert.True(Encoding.UTF8.GetByteCount(payload) <= 750);
    }

    private static byte[] CreatePngBytes()
    {
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
            24, 24, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        var visual = new System.Windows.Media.DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            drawing.DrawRectangle(
                new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb(180, 80, 60)),
                null,
                new System.Windows.Rect(0, 0, 24, 24));
        }
        bitmap.Render(visual);

        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }


    [Fact]
    public void Parse_AcceptsVCard4Base64DataUriPhoto()
    {
        var png = CreatePngBytes();
        var dataUri = "data:image/png;base64," + Convert.ToBase64String(png);
        var card = "BEGIN:VCARD\nVERSION:4.0\nFN:Data URI Photo\nPHOTO:" +
                   dataUri + "\nEND:VCARD";

        var contact = Assert.Single(_service.Parse(card).Contacts);
        Assert.True(contact.HasPhoto);
        Assert.NotNull(new ProfilePhotoService().DecodeBase64ToImage(contact.PhotoBase64));
    }

    [Fact]
    public void Parse_SkipsCompletelyEmptyCardsAndReportsWarnings()
    {
        const string content =
            "BEGIN:VCARD\nVERSION:3.0\nEND:VCARD\n" +
            "BEGIN:VCARD\nFN:Kept Contact\nEND:VCARD\n";

        var result = _service.Parse(content);
        Assert.Single(result.Contacts);
        Assert.Equal(1, result.SkippedCount);
        Assert.NotEmpty(result.Warnings);
    }
}
