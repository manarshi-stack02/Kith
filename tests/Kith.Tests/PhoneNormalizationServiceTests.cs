using Kith.Models;
using Kith.Services;

namespace Kith.Tests;

public sealed class PhoneNormalizationServiceTests
{
    private readonly PhoneNormalizationService _service = new();

    [Fact]
    public void BuildPreview_ReturnsOnlyEligibleChangedPrimaryAndSecondaryFields()
    {
        var contacts = new[]
        {
            new Contact
            {
                Id = "1",
                FullName = "Asha Sen",
                PhonePrimary = "8777495343",
                PhoneSecondary = "033 2570 1122"
            },
            new Contact
            {
                Id = "2",
                FullName = "Riya Das",
                PhonePrimary = "+91 87774 95343",
                PhoneSecondary = "+44 7700 900123"
            },
            new Contact
            {
                Id = "3",
                FullName = "Mira Roy",
                PhonePrimary = "98300-12345",
                PhoneSecondary = "08777495343"
            }
        };

        var preview = _service.BuildPreview(contacts);

        Assert.Equal(3, preview.Count);
        Assert.Collection(
            preview,
            primary =>
            {
                Assert.Equal("1", primary.ContactId);
                Assert.Equal("Asha Sen", primary.FullName);
                Assert.Equal("Primary", primary.FieldName);
                Assert.Equal("8777495343", primary.OldValue);
                Assert.Equal("+91 87774 95343", primary.NewValue);
                Assert.True(primary.IsSelected);
            },
            secondContactPrimary =>
            {
                Assert.Equal("3", secondContactPrimary.ContactId);
                Assert.Equal("Primary", secondContactPrimary.FieldName);
                Assert.Equal("98300-12345", secondContactPrimary.OldValue);
                Assert.Equal("+91 98300 12345", secondContactPrimary.NewValue);
            },
            secondContactSecondary =>
            {
                Assert.Equal("3", secondContactSecondary.ContactId);
                Assert.Equal("Secondary", secondContactSecondary.FieldName);
                Assert.Equal("08777495343", secondContactSecondary.OldValue);
                Assert.Equal("+91 87774 95343", secondContactSecondary.NewValue);
            });
    }

    [Fact]
    public void BuildPreview_AlreadyNormalisedAndNonMobileNumbersProduceNoItems()
    {
        var contacts = new[]
        {
            new Contact
            {
                Id = "1",
                FullName = "Formatted",
                PhonePrimary = "+91 87774 95343",
                PhoneSecondary = "+91 98300 12345"
            },
            new Contact
            {
                Id = "2",
                FullName = "Landline",
                PhonePrimary = "033 2570 1122",
                PhoneSecondary = "1800-123-4567"
            },
            new Contact
            {
                Id = "3",
                FullName = "International",
                PhonePrimary = "+44 7700 900123",
                PhoneSecondary = "+1 415 555 0199"
            }
        };

        Assert.Empty(_service.BuildPreview(contacts));
    }

    [Fact]
    public void ApplyChanges_UpdatesOnlySelectedItemsAndOnlyModifiedTimestamps()
    {
        var originalTimestamp = new DateTime(2024, 1, 2, 3, 4, 5);
        var contacts = new[]
        {
            new Contact
            {
                Id = "1",
                FullName = "Asha Sen",
                PhonePrimary = "8777495343",
                PhoneSecondary = "9830012345",
                LastUpdated = originalTimestamp
            },
            new Contact
            {
                Id = "2",
                FullName = "Riya Das",
                PhonePrimary = "033 2570 1122",
                PhoneSecondary = "+44 7700 900123",
                LastUpdated = originalTimestamp
            }
        };

        var preview = _service.BuildPreview(contacts);
        Assert.Equal(2, preview.Count);
        preview.Single(item => item.FieldName == "Secondary").IsSelected = false;

        var updated = _service.ApplyChanges(contacts, preview);

        Assert.Equal("+91 87774 95343", updated[0].PhonePrimary);
        Assert.Equal("9830012345", updated[0].PhoneSecondary);
        Assert.True(updated[0].LastUpdated > originalTimestamp);

        Assert.Equal("033 2570 1122", updated[1].PhonePrimary);
        Assert.Equal("+44 7700 900123", updated[1].PhoneSecondary);
        Assert.Equal(originalTimestamp, updated[1].LastUpdated);

        // The source collection is never modified by applying the preview.
        Assert.Equal("8777495343", contacts[0].PhonePrimary);
        Assert.Equal(originalTimestamp, contacts[0].LastUpdated);
        Assert.NotSame(contacts[0], updated[0]);
        Assert.NotSame(contacts[1], updated[1]);
    }

    [Fact]
    public void ApplyChanges_IgnoresPreviewItemsWhoseOldValueNoLongerMatches()
    {
        var contact = new Contact
        {
            Id = "1",
            FullName = "Asha Sen",
            PhonePrimary = "+91 70000 12345",
            LastUpdated = new DateTime(2024, 1, 2)
        };

        var stale = new PhoneNormalizationItem(
            "1",
            "Asha Sen",
            "Primary",
            "8777495343",
            "+91 87774 95343");

        var updated = Assert.Single(_service.ApplyChanges([contact], [stale]));

        Assert.Equal("+91 70000 12345", updated.PhonePrimary);
        Assert.Equal(contact.LastUpdated, updated.LastUpdated);
    }

    [Fact]
    public void ApplyChanges_NoSelectedItemsLeavesTimestampsUnchanged()
    {
        var contact = new Contact
        {
            Id = "1",
            FullName = "Asha Sen",
            PhonePrimary = "8777495343",
            LastUpdated = new DateTime(2024, 1, 2)
        };
        var change = Assert.Single(_service.BuildPreview([contact]));
        change.IsSelected = false;

        var updated = Assert.Single(_service.ApplyChanges([contact], [change]));

        Assert.Equal("8777495343", updated.PhonePrimary);
        Assert.Equal(contact.LastUpdated, updated.LastUpdated);
    }
}
