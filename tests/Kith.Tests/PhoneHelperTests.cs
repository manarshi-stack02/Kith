using Kith.Helpers;

namespace Kith.Tests;

public sealed class PhoneHelperTests
{
    [Theory]
    [InlineData("+91 (98765)-43210", "919876543210")]
    [InlineData(" 001-234 [567] ", "001234567")]
    [InlineData("(033) 4000-1234", "03340001234")]
    public void DigitsOnly_RemovesFormattingCharacters(string input, string expected)
    {
        Assert.Equal(expected, PhoneHelper.DigitsOnly(input));
    }

    [Fact]
    public void DigitsOnly_NullOrWhitespaceReturnsEmptyString()
    {
        Assert.Equal(string.Empty, PhoneHelper.DigitsOnly(null));
        Assert.Equal(string.Empty, PhoneHelper.DigitsOnly("   "));
    }

    [Fact]
    public void GetWhatsAppUrl_TenDigitIndianNumberAddsCountryCode()
    {
        Assert.Equal(
            "https://wa.me/919876543210",
            PhoneHelper.GetWhatsAppUrl("98765 43210"));
    }

    [Fact]
    public void GetWhatsAppUrl_IndianTrunkZeroIsRemovedBeforeAddingCountryCode()
    {
        Assert.Equal(
            "https://wa.me/919876543210",
            PhoneHelper.GetWhatsAppUrl("09876543210"));
    }

    [Fact]
    public void GetWhatsAppUrl_InternationalPlusNumberIsNotRewritten()
    {
        Assert.Equal(
            "https://wa.me/442071234567",
            PhoneHelper.GetWhatsAppUrl("+44 (20) 7123-4567"));
    }

    [Fact]
    public void GetWhatsAppUrl_IndianPlusNumberDoesNotReceiveDuplicateCountryCode()
    {
        Assert.Equal(
            "https://wa.me/919876543210",
            PhoneHelper.GetWhatsAppUrl("+91 98765 43210"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Call me")]
    [InlineData("123456")]
    [InlineData("+1-23")]
    public void GetWhatsAppUrl_NullEmptyNonNumericAndShortNumbersReturnNull(string? input)
    {
        Assert.Null(PhoneHelper.GetWhatsAppUrl(input));
    }
}