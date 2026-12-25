using Kith.Services;

namespace Kith.Tests;

public sealed class IsdCodeServiceTests
{
    private readonly IsdCodeService _service = new();

    [Fact]
    public void AllCodes_Loads247UniqueCompleteEntries()
    {
        var entries = _service.AllCodes;

        Assert.Equal(247, entries.Count);
        Assert.Equal(247, entries.Select(entry => entry.Iso2).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(
            entries.OrderBy(entry => entry.Country, StringComparer.OrdinalIgnoreCase).Select(entry => entry.Iso2),
            entries.Select(entry => entry.Iso2));
        Assert.All(entries, entry =>
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.Country));
            Assert.False(string.IsNullOrWhiteSpace(entry.Iso2));
            Assert.Equal(2, entry.Iso2.Length);
            Assert.False(string.IsNullOrWhiteSpace(entry.DialCode));
            Assert.StartsWith("+", entry.DialCode);
            Assert.Equal($"{entry.Country} ({entry.DialCode})", entry.DisplayLabel);
        });
    }

    [Fact]
    public void DefaultEntry_IsIndia()
    {
        Assert.Equal("India", _service.DefaultEntry.Country);
        Assert.Equal("IN", _service.DefaultEntry.Iso2);
        Assert.Equal("+91", _service.DefaultEntry.DialCode);
        Assert.Equal("India (+91)", _service.DefaultEntry.DisplayLabel);
    }

    [Theory]
    [InlineData("US", "+1", "United States (+1)")]
    [InlineData("GB", "+44", "United Kingdom (+44)")]
    [InlineData("AE", "+971", "United Arab Emirates (+971)")]
    [InlineData("BD", "+880", "Bangladesh (+880)")]
    [InlineData("SG", "+65", "Singapore (+65)")]
    public void FindByIso2_ReturnsExpectedCountryAndDialCode(
        string iso2,
        string dialCode,
        string label)
    {
        var entry = _service.FindByIso2(iso2);

        Assert.NotNull(entry);
        Assert.Equal(dialCode, entry!.DialCode);
        Assert.Equal(label, entry.DisplayLabel);
    }

    [Fact]
    public void FindByDialCode_PrefersUnitedStatesForSharedPlusOne()
    {
        Assert.Equal("US", _service.FindByDialCode("+1")?.Iso2);
    }


    [Theory]
    [InlineData("+91", "IN")]
    [InlineData("+1", "US")]
    [InlineData("+44", "GB")]
    [InlineData("+7", "RU")]
    [InlineData("+61", "AU")]
    [InlineData("+1-684", "AS")]
    public void FindByDialCode_ReturnsExpectedCountry(string dialCode, string expectedIso2)
    {
        Assert.Equal(expectedIso2, _service.FindByDialCode(dialCode)?.Iso2);
    }

    [Fact]
    public void Search_MatchesCountryIsoAndDialCode()
    {
        Assert.Contains(_service.Search("India"), entry => entry.Iso2 == "IN");
        Assert.Contains(_service.Search("US"), entry => entry.Iso2 == "US");
        Assert.Contains(_service.Search("AE"), entry => entry.Iso2 == "AE");
        Assert.Contains(_service.Search("+91"), entry => entry.Iso2 == "IN");
        Assert.Contains(_service.Search("91"), entry => entry.Iso2 == "IN");
        Assert.Contains(_service.Search("880"), entry => entry.Iso2 == "BD");
        Assert.Contains(_service.Search("Singapore"), entry => entry.Iso2 == "SG");
    }
}
