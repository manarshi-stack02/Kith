using Kith.Models;
using Kith.Services;

namespace Kith.Tests;

public sealed class ContactFilterServiceTests
{
    private const string AllCategories = "All Categories";
    private readonly ContactFilterService _service = new();

    [Fact]
    public void FilterContacts_SearchesTextAcrossAllContactFields()
    {
        var contacts = new[]
        {
            new Contact { FullName = "Needle Name" },
            new Contact { PhonePrimary = "Needle Primary Phone" },
            new Contact { PhoneSecondary = "Needle Secondary Phone" },
            new Contact { Email = "needle@example.com" },
            new Contact { Company = "Needle Company" },
            new Contact { Category = "Needle Category" },
            new Contact { Address = "Needle Address" },
            new Contact { Notes = "Needle Notes" }
        };

        foreach (var contact in contacts)
        {
            var matches = _service.FilterContacts(
                [contact],
                "needle",
                AllCategories,
                AllCategories);

            Assert.Single(matches);
        }
    }

    [Fact]
    public void FilterContacts_SearchesPhoneUsingDigitsOnly()
    {
        var contact = new Contact
        {
            FullName = "Phone Contact",
            PhonePrimary = "+91 98300 12345"
        };

        var matches = _service.FilterContacts(
            [contact],
            "98300-123",
            AllCategories,
            AllCategories);

        Assert.Same(contact, Assert.Single(matches));
    }

    [Fact]
    public void FilterContacts_FiltersCategoryCaseInsensitively()
    {
        var client = new Contact { FullName = "Client Contact", Category = "Client" };
        var vendor = new Contact { FullName = "Vendor Contact", Category = "Vendor" };

        var matches = _service.FilterContacts(
            [client, vendor],
            string.Empty,
            "client",
            AllCategories);

        Assert.Same(client, Assert.Single(matches));
    }

    [Fact]
    public void SortContacts_SortsByNameCaseInsensitively()
    {
        var contacts = new[]
        {
            new Contact { FullName = "Zoe" },
            new Contact { FullName = "manarshi" },
            new Contact { FullName = "Aarav" }
        };

        var sorted = _service.SortContacts(contacts);

        Assert.Equal(
            new[] { "Aarav", "manarshi", "Zoe" },
            sorted.Select(c => c.FullName));
    }

    [Fact]
    public void FilterContacts_EmptyQueryReturnsAllContactsInInputOrder()
    {
        var first = new Contact { FullName = "Zoe" };
        var second = new Contact { FullName = "Aarav" };
        var contacts = new[] { first, second };

        var matches = _service.FilterContacts(
            contacts,
            "   ",
            AllCategories,
            AllCategories);

        Assert.Equal(new[] { first, second }, matches);
    }

    [Fact]
    public void BuildCategoryOptions_AddsAllLabelAndDistinctSortedCategories()
    {
        var contacts = new[]
        {
            new Contact { Category = "Vendor" },
            new Contact { Category = "client" },
            new Contact { Category = "Client" },
            new Contact { Category = " " }
        };

        var options = _service.BuildCategoryOptions(contacts, AllCategories);

        Assert.Equal(new[] { AllCategories, "client", "Vendor" }, options);
    }

    [Theory]
    [InlineData(0, 0, "0 contacts")]
    [InlineData(1, 1, "1 contact")]
    [InlineData(4, 4, "4 contacts")]
    [InlineData(2, 5, "2 of 5")]
    public void BuildCountSummary_PreservesExistingText(
        int filteredCount,
        int totalCount,
        string expected)
    {
        Assert.Equal(expected, _service.BuildCountSummary(filteredCount, totalCount));
    }
}