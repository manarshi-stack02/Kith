using Kith.Models;
using Kith.Services;

namespace Kith.Tests;

public sealed class ContactShareServiceTests
{
    private readonly ContactShareService _service = new();

    private static Contact FullContact() => new()
    {
        FullName = "Manarshi Kumar Roy",
        Category = "Advocate",
        Company = "Calcutta High Court",
        PhonePrimary = "+91 87774 95343",
        PhoneSecondary = "+91 80137 79304",
        Email = "adv.manarshi@gmail.com",
        Address = "Baguiati, Kolkata- 700059",
        Notes = "Available after 5 PM."
    };

    [Fact]
    public void FormattedCard_IncludesOnlyPopulatedFieldsInReadableOrder()
    {
        var result = _service.FormatContact(FullContact(), ContactShareFormat.FormattedCard);

        Assert.Equal(
            "Manarshi Kumar Roy\r\n" +
            "Role: Advocate · Calcutta High Court\r\n" +
            "Phone: +91 87774 95343\r\n" +
            "Alt Phone: +91 80137 79304\r\n" +
            "Email: adv.manarshi@gmail.com\r\n" +
            "Address: Baguiati, Kolkata- 700059",
            result);
        Assert.DoesNotContain("Notes:", result);
    }

    [Fact]
    public void NameAndPhone_UsesBothPhonesAndFallsBackToEmail()
    {
        Assert.Equal(
            "Manarshi Kumar Roy: +91 87774 95343 / +91 80137 79304",
            _service.FormatContact(FullContact(), ContactShareFormat.NameAndPhone));

        var emailOnly = new Contact { FullName = "Sparse Person", Email = "sparse@example.com" };
        Assert.Equal(
            "Sparse Person: sparse@example.com",
            _service.FormatContact(emailOnly, ContactShareFormat.NameAndPhone));
    }

    [Fact]
    public void CompactOneLiner_CombinesNameRolePhonesAndEmail()
    {
        Assert.Equal(
            "Manarshi Kumar Roy (Advocate, Calcutta High Court) | +91 87774 95343 | adv.manarshi@gmail.com",
            _service.FormatContact(FullContact(), ContactShareFormat.CompactOneLiner));
    }

    [Fact]
    public void FullDetails_IncludesNotesButNeverEmptyLabels()
    {
        var full = _service.FormatContact(FullContact(), ContactShareFormat.FullDetails);
        Assert.EndsWith("Notes: Available after 5 PM.", full);

        var sparse = new Contact
        {
            FullName = "Sparse Person",
            PhonePrimary = " ",
            PhoneSecondary = string.Empty,
            Email = " ",
            Address = null!,
            Notes = " "
        };

        var sparseCard = _service.FormatContact(sparse, ContactShareFormat.FullDetails);
        Assert.Equal("Sparse Person", sparseCard);
        Assert.DoesNotContain("Phone:", sparseCard);
        Assert.DoesNotContain("Alt Phone:", sparseCard);
        Assert.DoesNotContain("Email:", sparseCard);
        Assert.DoesNotContain("Address:", sparseCard);
        Assert.DoesNotContain("Notes:", sparseCard);
        Assert.DoesNotContain("\r\n\r\n", sparseCard);
    }

    [Fact]
    public void MultiContactFormatting_UsesCardSeparatorsOnlyForCardFormats()
    {
        var first = FullContact();
        var second = new Contact
        {
            FullName = "Shalomi Basu",
            PhonePrimary = "+91 90517 54965",
            Notes = "My wife"
        };

        var cards = _service.FormatContacts([first, second], ContactShareFormat.FormattedCard);
        Assert.Contains("\r\n---\r\n", cards);
        Assert.Equal(2, cards.Split("\r\n---\r\n", StringSplitOptions.None).Length);

        var fullDetails = _service.FormatContacts([first, second], ContactShareFormat.FullDetails);
        Assert.Contains("\r\n---\r\n", fullDetails);
        Assert.Contains("Notes: My wife", fullDetails);

        var names = _service.FormatContacts([first, second], ContactShareFormat.NameAndPhone);
        Assert.Equal(2, names.Split("\r\n", StringSplitOptions.None).Length);
        Assert.DoesNotContain("---", names);

        var compact = _service.FormatContacts([first, second], ContactShareFormat.CompactOneLiner);
        Assert.Equal(2, compact.Split("\r\n", StringSplitOptions.None).Length);
        Assert.DoesNotContain("---", compact);
    }

    [Fact]
    public void FormatContacts_EmptySequenceReturnsEmptyString()
    {
        Assert.Equal(string.Empty, _service.FormatContacts([], ContactShareFormat.FormattedCard));
    }
}
