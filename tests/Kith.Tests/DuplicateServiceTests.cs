using Kith.Models;
using Kith.Services;

namespace Kith.Tests;

public sealed class DuplicateServiceTests
{
    private readonly DuplicateService _service = new();

    [Fact]
    public void FindPotentialDuplicates_MatchesIndianPhonesAcrossFormats()
    {
        var candidate = new Contact
        {
            Id = "new",
            FullName = "Candidate Person",
            PhonePrimary = "+91 98300 12345"
        };
        var existing = new Contact
        {
            Id = "existing",
            FullName = "Different Person",
            PhonePrimary = "9830012345"
        };

        var matches = _service.FindPotentialDuplicates(candidate, [existing]);

        var match = Assert.Single(matches);
        Assert.Same(existing, match.ExistingContact);
        Assert.Contains("Phone number matches", match.Reasons);
    }

    [Fact]
    public void FindPotentialDuplicates_MatchesEmailWithoutCaseSensitivity()
    {
        var candidate = new Contact
        {
            Id = "new",
            FullName = "Candidate Person",
            Email = "  ADV.MANARSHI@EXAMPLE.COM "
        };
        var existing = new Contact
        {
            Id = "existing",
            FullName = "Different Person",
            Email = "adv.manarshi@example.com"
        };

        var matches = _service.FindPotentialDuplicates(candidate, [existing]);

        var match = Assert.Single(matches);
        Assert.Contains("Email address matches", match.Reasons);
    }

    [Fact]
    public void FindPotentialDuplicates_ReturnsNoMatchForUnrelatedContacts()
    {
        var candidate = new Contact
        {
            Id = "new",
            FullName = "Alice Example",
            PhonePrimary = "9830012345",
            Email = "alice@example.com"
        };
        var existing = new Contact
        {
            Id = "existing",
            FullName = "Robert Person",
            PhonePrimary = "9876543210",
            Email = "robert@example.net"
        };

        var matches = _service.FindPotentialDuplicates(candidate, [existing]);

        Assert.Empty(matches);
    }

    [Fact]
    public void FindPotentialDuplicates_ExcludesCurrentContactWhenEditing()
    {
        var existing = new Contact
        {
            Id = "contact-1",
            FullName = "Manarshi Kumar Roy",
            PhonePrimary = "+91 98300 12345",
            Email = "manarshi@example.com"
        };
        var editedCandidate = existing.Clone();

        var matches = _service.FindPotentialDuplicates(
            editedCandidate,
            [existing],
            excludeContactId: "CONTACT-1");

        Assert.Empty(matches);
    }
}