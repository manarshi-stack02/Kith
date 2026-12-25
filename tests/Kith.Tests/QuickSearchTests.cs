using Kith.Models;
using Kith.Services;

namespace Kith.Tests;

public sealed class QuickSearchTests
{
    [Fact]
    public void GetBestCopyableValue_PrefersPrimaryPhone()
    {
        var contact = new Contact
        {
            PhonePrimary = "  +91 98300 12345 ",
            PhoneSecondary = "8013779304",
            Email = "person@example.com"
        };

        Assert.Equal("+91 98300 12345", QuickSearchService.GetBestCopyableValue(contact));
    }

    [Fact]
    public void GetBestCopyableValue_FallsBackToSecondaryPhone()
    {
        var contact = new Contact
        {
            PhoneSecondary = "8013779304",
            Email = "person@example.com"
        };

        Assert.Equal("8013779304", QuickSearchService.GetBestCopyableValue(contact));
    }

    [Fact]
    public void GetBestCopyableValue_FallsBackToEmail()
    {
        var contact = new Contact
        {
            Email = "person@example.com"
        };

        Assert.Equal("person@example.com", QuickSearchService.GetBestCopyableValue(contact));
    }

    [Fact]
    public void GetBestCopyableValue_ReturnsNullWhenNoValueExists()
    {
        Assert.Null(QuickSearchService.GetBestCopyableValue(new Contact()));
        Assert.Null(QuickSearchService.GetBestCopyableValue(null));
    }
}
