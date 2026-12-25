using Kith.Models;
using Kith.Services;

namespace Kith.Tests;

public sealed class QrCodeServiceTests
{
    private readonly QrCodeService _service = new();

    [Fact]
    public void GenerateContactQrPng_ReturnsValidPngForMinimalContact()
    {
        var bytes = _service.GenerateContactQrPng(
            new Contact { FullName = "Asha Sen" });

        AssertPng(bytes);
    }

    [Fact]
    public void GenerateContactQrPng_HandlesLongAddressAndNotes()
    {
        var bytes = _service.GenerateContactQrPng(new Contact
        {
            FullName = "Asha Sen",
            PhonePrimary = "+919876543210",
            PhoneSecondary = "+911234567890",
            Email = "asha@example.com",
            Company = "Example Limited",
            Address = new string('A', 2400),
            Notes = new string('N', 2500)
        });

        AssertPng(bytes);
    }

    private static void AssertPng(byte[] bytes)
    {
        Assert.True(bytes.Length > 8);
        Assert.Equal(
            new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A },
            bytes[..8]);
    }
}
