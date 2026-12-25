using Kith.Models;
using Kith.Services;

namespace Kith.Tests;

public sealed class ContactStoreServiceTests
{
    private readonly ContactStoreService _service =
        new(new DuplicateService());

    [Fact]
    public void PrepareAdd_DoesNotMutateSourceWhenSaveFails()
    {
        var existing = new Contact
        {
            Id = "existing-1",
            FullName = "Existing Person",
            PhonePrimary = "9830012345"
        };
        var existingContacts = new List<Contact> { existing };

        var candidate = new Contact
        {
            FullName = "New Person",
            PhonePrimary = "7000012345"
        };
        var candidateTimestamp = candidate.LastUpdated;
        var timestamp = new DateTime(2026, 12, 25, 10, 30, 0);

        var mutation = _service.PrepareAdd(
            existingContacts,
            candidate,
            timestamp);

        Assert.StartsWith("C-", mutation.SelectedContactId);
        var added = Assert.Single(mutation.Contacts, c => c.FullName == "New Person");
        Assert.Equal(timestamp, added.LastUpdated);
        Assert.NotSame(existing, mutation.Contacts[0]);

        Assert.Throws<IOException>(() => SimulateSaveFailure(mutation));

        Assert.Same(existing, Assert.Single(existingContacts));
        Assert.Equal("Existing Person", existing.FullName);
        Assert.Equal(string.Empty, candidate.Id);
        Assert.Equal(candidateTimestamp, candidate.LastUpdated);
        Assert.Single(existingContacts);
    }

    [Fact]
    public void PrepareUpdate_DoesNotMutateSourceWhenSaveFails()
    {
        var existing = new Contact
        {
            Id = "contact-1",
            FullName = "Original Name",
            PhonePrimary = "9830012345"
        };
        var existingContacts = new List<Contact> { existing };

        var edited = new Contact
        {
            Id = "contact-1",
            FullName = "Updated Name",
            PhonePrimary = "7000012345"
        };
        var timestamp = new DateTime(2026, 12, 25, 11, 0, 0);

        var mutation = _service.PrepareUpdate(
            existingContacts,
            "contact-1",
            edited,
            timestamp);

        Assert.NotNull(mutation);
        var updated = Assert.Single(mutation!.Contacts);
        Assert.Equal("Updated Name", updated.FullName);
        Assert.Equal(timestamp, updated.LastUpdated);
        Assert.NotSame(existing, updated);

        Assert.Throws<IOException>(() => SimulateSaveFailure(mutation!));

        Assert.Same(existing, Assert.Single(existingContacts));
        Assert.Equal("Original Name", existing.FullName);
        Assert.Equal("9830012345", existing.PhonePrimary);
    }

    [Fact]
    public void PrepareDelete_DoesNotMutateSourceWhenSaveFails()
    {
        var first = new Contact { Id = "1", FullName = "Keep Me" };
        var second = new Contact { Id = "2", FullName = "Delete Me" };
        var existingContacts = new List<Contact> { first, second };

        var mutation = _service.PrepareDelete(
            existingContacts,
            "2",
            "Delete Me");

        Assert.Single(mutation.Contacts);
        Assert.Equal("1", mutation.Contacts[0].Id);
        Assert.NotSame(first, mutation.Contacts[0]);

        Assert.Throws<IOException>(() => SimulateSaveFailure(mutation));

        Assert.Equal(2, existingContacts.Count);
        Assert.Same(first, existingContacts[0]);
        Assert.Same(second, existingContacts[1]);
    }

    [Fact]
    public void PrepareCsvImport_MergesWithDuplicatePoliciesAndReportsCounts()
    {
        var existing = new Contact
        {
            Id = "existing-1",
            FullName = "Stored Existing Person",
            PhonePrimary = "9830012345"
        };
        var existingContacts = new List<Contact> { existing };

        var imported = new List<Contact>
        {
            new()
            {
                FullName = "Imported Phone Duplicate",
                PhonePrimary = "+91 98300 12345"
            },
            new()
            {
                FullName = "Fresh Imported Person",
                Email = "fresh@example.com"
            },
            new()
            {
                FullName = "Second Imported Duplicate",
                Email = "FRESH@example.com"
            }
        };

        var importResult = new CsvImportResult(
            imported,
            DataRows: 5,
            SkippedBlankRows: 1,
            SkippedInvalidRows: 1,
            MappedColumns: ["FullName", "PhonePrimary", "Email"],
            UnrecognizedHeaders: []);

        var plan = _service.PrepareCsvImport(existingContacts, importResult);

        Assert.Equal(3, plan.ValidContacts.Count);
        Assert.Equal(2, plan.PossibleDuplicates.Count);
        Assert.All(plan.ValidContacts, contact =>
            Assert.StartsWith("C-", contact.Id));

        var skipSummary = plan.GetSummary(
            DuplicateImportPolicy.SkipPossibleDuplicates);

        Assert.Equal(1, skipSummary.ImportedCount);
        Assert.Equal(2, skipSummary.SkippedDuplicateCount);
        Assert.Equal(1, skipSummary.InvalidRowCount);
        Assert.Equal(1, skipSummary.BlankRowCount);
        Assert.Equal(2, skipSummary.PossibleDuplicateCount);

        var skipMerge = plan.MergeWith(
            existingContacts,
            DuplicateImportPolicy.SkipPossibleDuplicates);

        Assert.Equal(2, skipMerge.Count);

        var includeSummary = plan.GetSummary(
            DuplicateImportPolicy.IncludeAll);

        Assert.Equal(3, includeSummary.ImportedCount);
        Assert.Equal(0, includeSummary.SkippedDuplicateCount);

        var includeMerge = plan.MergeWith(
            existingContacts,
            DuplicateImportPolicy.IncludeAll);

        Assert.Equal(4, includeMerge.Count);

        // Planning never alters either the existing contacts or parsed CSV rows.
        Assert.Same(existing, Assert.Single(existingContacts));
        Assert.All(imported, contact => Assert.Equal(string.Empty, contact.Id));
    }


    [Fact]
    public void PrepareVCardImport_UsesTheSameDuplicatePolicyAndMergePipeline()
    {
        var existing = new Contact
        {
            Id = "existing-1",
            FullName = "Stored Person",
            PhonePrimary = "9830012345"
        };

        var parsed = new VCardService().Parse(
            "BEGIN:VCARD\nFN:Stored Person\nTEL;TYPE=CELL:+919830012345\nEND:VCARD\n" +
            "BEGIN:VCARD\nFN:Fresh Person\nTEL;TYPE=CELL:7000012345\nEND:VCARD");

        var plan = _service.PrepareVCardImport([existing], parsed);

        Assert.Equal(2, plan.ValidContacts.Count);
        Assert.Single(plan.PossibleDuplicates);
        Assert.Equal(1, plan.GetSummary(DuplicateImportPolicy.SkipPossibleDuplicates).ImportedCount);
        Assert.Equal(2, plan.GetSummary(DuplicateImportPolicy.IncludeAll).ImportedCount);
        Assert.Equal(2, plan.MergeWith(
            [existing],
            DuplicateImportPolicy.SkipPossibleDuplicates).Count);
    }


    [Fact]
    public void PrepareUpdate_PreservesExistingPhotoWhenIncomingIsEmpty()
    {
        var existing = new Contact
        {
            Id = "photo-1",
            FullName = "Photo Contact",
            PhotoBase64 = "existing-photo"
        };

        var incoming = new Contact
        {
            Id = "photo-1",
            FullName = "Updated Name"
        };

        var result = _service.PrepareUpdate([existing], "photo-1", incoming);
        Assert.NotNull(result);
        Assert.Equal("existing-photo", Assert.Single(result!.Contacts).PhotoBase64);
    }

    [Fact]
    public void PrepareUpdate_AdoptsIncomingPhotoWhenExistingIsEmpty()
    {
        var existing = new Contact { Id = "photo-2", FullName = "Photo Contact" };
        var incoming = new Contact
        {
            Id = "photo-2",
            FullName = "Photo Contact",
            PhotoBase64 = "new-photo"
        };

        var result = _service.PrepareUpdate([existing], "photo-2", incoming);
        Assert.NotNull(result);
        Assert.Equal("new-photo", Assert.Single(result!.Contacts).PhotoBase64);
    }


    [Fact]
    public void MergeWith_SkippedDuplicateAdoptsPhotoOnlyWhenStoredContactHasNoPhoto()
    {
        var storedWithoutPhoto = new Contact
        {
            Id = "stored-empty",
            FullName = "Stored Person",
            PhonePrimary = "9830012345"
        };
        var storedWithPhoto = new Contact
        {
            Id = "stored-photo",
            FullName = "Existing Photo Person",
            PhonePrimary = "7000012345",
            PhotoBase64 = "keep-this-photo"
        };

        var imported = new[]
        {
            new Contact
            {
                FullName = "Stored Person Duplicate",
                PhonePrimary = "+919830012345",
                PhotoBase64 = "incoming-photo"
            },
            new Contact
            {
                FullName = "Existing Photo Person",
                PhonePrimary = "+917000012345",
                PhotoBase64 = string.Empty
            }
        };

        var plan = _service.PrepareImport(
            [storedWithoutPhoto, storedWithPhoto],
            imported);

        var merged = plan.MergeWith(
            [storedWithoutPhoto, storedWithPhoto],
            DuplicateImportPolicy.SkipPossibleDuplicates);

        Assert.Equal("incoming-photo",
            merged.Single(contact => contact.Id == "stored-empty").PhotoBase64);
        Assert.Equal("keep-this-photo",
            merged.Single(contact => contact.Id == "stored-photo").PhotoBase64);
        Assert.Empty(Assert.Single(imported, contact =>
            contact.FullName == "Existing Photo Person").PhotoBase64);
    }


    [Fact]
    public void DeleteContacts_RemovesSelectedIdsOnceAndIgnoresUnknownIds()
    {
        var first = new Contact { Id = "1", FullName = "Keep One" };
        var second = new Contact { Id = "2", FullName = "Remove Two" };
        var third = new Contact { Id = "3", FullName = "Remove Three" };
        var fourth = new Contact { Id = "4", FullName = "Keep Four" };
        var original = new[] { first, second, third, fourth };

        var result = _service.DeleteContacts(original, ["2", "3", "missing", "2"]);

        Assert.Equal(2, result.RemovedCount);
        Assert.Equal(new[] { "1", "4" }, result.Contacts.Select(contact => contact.Id));
        Assert.NotSame(first, result.Contacts[0]);
        Assert.NotSame(fourth, result.Contacts[1]);
        Assert.Equal(4, original.Length);
        Assert.Equal("Remove Two", second.FullName);
        Assert.Equal("Remove Three", third.FullName);
    }

    [Fact]
    public void DeleteContacts_DeletingAllContactsReturnsEmptyListAndExactCount()
    {
        IReadOnlyList<Contact> original = new[]
        {
            new Contact { Id = "1", FullName = "First" },
            new Contact { Id = "2", FullName = "Second" }
        };

        var result = _service.DeleteContacts(original, ["1", "2"]);
        Assert.Equal(2, result.RemovedCount);
        Assert.Empty(result.Contacts);
    }

    [Fact]
    public void DeleteContacts_UnknownIdsLeaveAllContactsIntactAsClones()
    {
        var first = new Contact { Id = "1", FullName = "First" };
        var second = new Contact { Id = "2", FullName = "Second" };

        var result = _service.DeleteContacts([first, second], ["unknown"]);

        Assert.Equal(0, result.RemovedCount);
        Assert.Equal(2, result.Contacts.Count);
        Assert.NotSame(first, result.Contacts[0]);
        Assert.NotSame(second, result.Contacts[1]);
    }

    private static void SimulateSaveFailure(ContactMutationResult mutation)
    {
        _ = mutation;
        throw new IOException("Simulated persistence failure.");
    }
}
