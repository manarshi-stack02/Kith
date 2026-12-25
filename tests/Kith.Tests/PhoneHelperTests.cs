using Kith.Services;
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


    [Theory]
    [InlineData("8777495343", "+91 87774 95343")]
    [InlineData("6123456789", "+91 61234 56789")]
    [InlineData("98300-12345", "+91 98300 12345")]
    [InlineData("08777495343", "+91 87774 95343")]
    [InlineData("+918777495343", "+91 87774 95343")]
    [InlineData("+91 8777495343", "+91 87774 95343")]
    [InlineData("918777495343", "+91 87774 95343")]
    [InlineData("00918777495343", "+91 87774 95343")]
    [InlineData("0091 87774 95343", "+91 87774 95343")]
    [InlineData("(98300) 12345", "+91 98300 12345")]
    public void NormalizeIndianMobile_FormatsValidIndianMobileNumbers(
        string input,
        string expected)
    {
        Assert.Equal(expected, PhoneHelper.NormalizeIndianMobile(input));
    }

    [Theory]
    [InlineData("033 2570 1122")]
    [InlineData("0332570112")]
    [InlineData("03325701122")]
    [InlineData("011-23456789")]
    [InlineData("+91 33 2570 1122")]
    [InlineData("1800-123-4567")]
    [InlineData("022 1234 5678")]
    [InlineData("08012345678")]
    [InlineData("01234567890")]
    public void NormalizeIndianMobile_LeavesLandlinesTollFreeAndAmbiguousNumbersUntouched(
        string input)
    {
        Assert.Equal(input, PhoneHelper.NormalizeIndianMobile(input));
    }

    [Theory]
    [InlineData("+44 7700 900123")]
    [InlineData("+1 415 555 0199")]
    [InlineData("+971 50 123 4567")]
    [InlineData("0044 7700 900123")]
    [InlineData("001 415 555 0199")]
    public void NormalizeIndianMobile_LeavesNonIndianInternationalNumbersUntouched(
        string input)
    {
        Assert.Equal(input, PhoneHelper.NormalizeIndianMobile(input));
    }

    [Fact]
    public void NormalizeIndianMobile_BlankReturnsEmptyAndOtherInputsAreTrimmed()
    {
        Assert.Equal(string.Empty, PhoneHelper.NormalizeIndianMobile(null));
        Assert.Equal(string.Empty, PhoneHelper.NormalizeIndianMobile("   "));
        Assert.Equal("+91 87774 95343", PhoneHelper.NormalizeIndianMobile("  8777495343  "));
        Assert.Equal("Call +91 8777495343", PhoneHelper.NormalizeIndianMobile("  Call +91 8777495343  "));
    }


    [Theory]
    [InlineData("+91", "8777495343", "+91 8777495343")]
    [InlineData("+ 91", "8777495343", "+91 8777495343")]
    [InlineData("+44", "7700 900123", "+44 7700 900123")]
    public void CombineIsdAndNumber_CombinesCountryCodeAndLocalNumber(
        string dialCode,
        string localNumber,
        string expected)
    {
        Assert.Equal(expected, PhoneHelper.CombineIsdAndNumber(dialCode, localNumber));
    }

    [Fact]
    public void CombineIsdAndNumber_BlankLocalNumberNeverReturnsBareCode()
    {
        Assert.Equal(string.Empty, PhoneHelper.CombineIsdAndNumber("+91", null));
        Assert.Equal(string.Empty, PhoneHelper.CombineIsdAndNumber("+91", "   "));
    }

    [Fact]
    public void CombineIsdAndNumber_PreservesAlreadyPrefixedInternationalNumberAndCleansWhitespace()
    {
        Assert.Equal(
            "+44 7700 900123",
            PhoneHelper.CombineIsdAndNumber("+91", " +44   7700   900123 "));
    }

    [Fact]
    public void SplitIsdAndNumber_ResolvesLongestSharedPlusOneSubCodeBeforeUnitedStates()
    {
        var catalog = new IsdCodeService().AllCodes;

        var (isd, local) = PhoneHelper.SplitIsdAndNumber(
            "+1-684 733 1234",
            catalog);

        Assert.Equal("AS", isd.Iso2);
        Assert.Equal("+1-684", isd.DialCode);
        Assert.Equal("733 1234", local);
    }

    [Theory]
    [InlineData("+91 8777495343", "IN", "+91", "8777495343")]
    [InlineData("+44 7700 900123", "GB", "+44", "7700 900123")]
    [InlineData("+1 415 555 0199", "US", "+1", "415 555 0199")]
    public void SplitIsdAndNumber_ResolvesInternationalPrefix(
        string phone,
        string expectedIso2,
        string expectedDialCode,
        string expectedLocal)
    {
        var (isd, local) = PhoneHelper.SplitIsdAndNumber(
            phone,
            new IsdCodeService().AllCodes);

        Assert.Equal(expectedIso2, isd.Iso2);
        Assert.Equal(expectedDialCode, isd.DialCode);
        Assert.Equal(expectedLocal, local);
    }

    [Fact]
    public void SplitIsdAndNumber_LegacyNumberUsesDefaultIsdWithoutChangingLocalText()
    {
        var (isd, local) = PhoneHelper.SplitIsdAndNumber(
            " 8777495343 ",
            new IsdCodeService().AllCodes);

        Assert.Equal("IN", isd.Iso2);
        Assert.Equal("8777495343", local);
    }

    [Fact]
    public void SplitIsdAndNumber_RespectsConfiguredFallbackCountry()
    {
        var (isd, local) = PhoneHelper.SplitIsdAndNumber(
            "415 555 0199",
            new IsdCodeService().AllCodes,
            "US");

        Assert.Equal("US", isd.Iso2);
        Assert.Equal("415 555 0199", local);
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