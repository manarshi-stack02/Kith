using Kith.Models;

namespace Kith.Services;

public enum DuplicateImportPolicy
{
    SkipPossibleDuplicates,
    IncludeAll
}

public sealed record ContactMutationResult(
    IReadOnlyList<Contact> Contacts,
    string? SelectedContactId,
    string SuccessMessage);

public sealed record ContactImportDuplicate(
    Contact ImportedContact,
    IReadOnlyList<DuplicateContactMatch> Matches);

public sealed record ContactImportSummary(
    int ImportedCount,
    int SkippedDuplicateCount,
    int InvalidRowCount,
    int BlankRowCount,
    int PossibleDuplicateCount);

/// <summary>
/// An immutable-by-convention preview of a contact import. Parsed contacts
/// are copied so ID assignment and merge preparation do not mutate parser
/// results or the current in-memory database.
/// </summary>
public sealed class ContactImportPlan
{
    private readonly IReadOnlyList<Contact> _validContacts;
    private readonly IReadOnlyList<ContactImportDuplicate> _possibleDuplicates;
    private readonly int _invalidRowCount;
    private readonly int _blankRowCount;

    internal ContactImportPlan(
        IReadOnlyList<Contact> validContacts,
        IReadOnlyList<ContactImportDuplicate> possibleDuplicates,
        int invalidRowCount,
        int blankRowCount)
    {
        _validContacts = validContacts;
        _possibleDuplicates = possibleDuplicates;
        _invalidRowCount = invalidRowCount;
        _blankRowCount = blankRowCount;
    }

    public IReadOnlyList<Contact> ValidContacts => _validContacts;

    public IReadOnlyList<ContactImportDuplicate> PossibleDuplicates =>
        _possibleDuplicates;

    public int SkippedInvalidRows => _invalidRowCount;

    public int SkippedBlankRows => _blankRowCount;

    public IReadOnlyList<Contact> GetContactsToImport(
        DuplicateImportPolicy policy)
    {
        if (policy == DuplicateImportPolicy.IncludeAll)
        {
            return _validContacts
                .Select(contact => contact.Clone())
                .ToList();
        }

        var duplicateContacts = new HashSet<Contact>(
            _possibleDuplicates.Select(item => item.ImportedContact));

        return _validContacts
            .Where(contact => !duplicateContacts.Contains(contact))
            .Select(contact => contact.Clone())
            .ToList();
    }

    public IReadOnlyList<Contact> MergeWith(
        IEnumerable<Contact> existingContacts,
        DuplicateImportPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(existingContacts);

        var merged = existingContacts
            .Select(contact => contact.Clone())
            .ToList();

        if (policy == DuplicateImportPolicy.SkipPossibleDuplicates)
        {
            // A skipped duplicate may still contribute a profile photo when
            // the saved contact does not have one. Never overwrite an existing
            // image with an empty or competing incoming value.
            foreach (var duplicate in _possibleDuplicates)
            {
                if (string.IsNullOrWhiteSpace(duplicate.ImportedContact.PhotoBase64))
                    continue;

                foreach (var match in duplicate.Matches)
                {
                    var stored = merged.FirstOrDefault(contact =>
                        string.Equals(
                            contact.Id,
                            match.ExistingContact.Id,
                            StringComparison.Ordinal));
                    if (stored is not null && string.IsNullOrWhiteSpace(stored.PhotoBase64))
                        stored.PhotoBase64 = duplicate.ImportedContact.PhotoBase64;
                }
            }
        }

        merged.AddRange(GetContactsToImport(policy));
        return merged;
    }

    public ContactImportSummary GetSummary(DuplicateImportPolicy policy)
    {
        var importedCount = GetContactsToImport(policy).Count;

        return new ContactImportSummary(
            ImportedCount: importedCount,
            SkippedDuplicateCount: _validContacts.Count - importedCount,
            InvalidRowCount: _invalidRowCount,
            BlankRowCount: _blankRowCount,
            PossibleDuplicateCount: _possibleDuplicates.Count);
    }
}

/// <summary>
/// Prepares contact mutations and import merge plans without performing UI,
/// file-dialog, clipboard, process, or persistence operations. Callers only
/// replace their current list after the prepared list has been saved.
/// </summary>
public sealed class ContactStoreService
{
    private readonly DuplicateService _duplicateService;

    public ContactStoreService(DuplicateService? duplicateService = null)
    {
        _duplicateService = duplicateService ?? new DuplicateService();
    }

    public ContactMutationResult PrepareAdd(
        IEnumerable<Contact> existingContacts,
        Contact newContact,
        DateTime? timestamp = null)
    {
        ArgumentNullException.ThrowIfNull(existingContacts);
        ArgumentNullException.ThrowIfNull(newContact);

        var workingCopy = CloneContacts(existingContacts);
        var contactToAdd = newContact.Clone();

        var usedIds = new HashSet<string>(
            workingCopy.Select(contact => contact.Id),
            StringComparer.OrdinalIgnoreCase);

        contactToAdd.Id = ExcelService.GenerateId(usedIds);
        contactToAdd.LastUpdated = timestamp ?? DateTime.Now;
        workingCopy.Add(contactToAdd);

        return new ContactMutationResult(
            workingCopy,
            contactToAdd.Id,
            $"Added {contactToAdd.FullName}.");
    }

    public ContactMutationResult? PrepareUpdate(
        IEnumerable<Contact> existingContacts,
        string selectedContactId,
        Contact updatedContact,
        DateTime? timestamp = null)
    {
        ArgumentNullException.ThrowIfNull(existingContacts);
        ArgumentException.ThrowIfNullOrWhiteSpace(selectedContactId);
        ArgumentNullException.ThrowIfNull(updatedContact);

        var workingCopy = CloneContacts(existingContacts);

        // Preserve the original code-behind's exact ID comparison semantics.
        var index = workingCopy.FindIndex(
            contact => contact.Id == selectedContactId);

        if (index < 0)
            return null;

        var replacement = updatedContact.Clone();

        // Preserve a stored photo when an edit/import supplies no replacement;
        // an incoming photo is adopted when the existing contact has none.
        var original = workingCopy[index];
        if (string.IsNullOrWhiteSpace(replacement.PhotoBase64))
            replacement.PhotoBase64 = original.PhotoBase64;

        replacement.LastUpdated = timestamp ?? DateTime.Now;
        workingCopy[index] = replacement;

        return new ContactMutationResult(
            workingCopy,
            replacement.Id,
            $"Updated {replacement.FullName}.");
    }

    /// <summary>
    /// Removes the requested IDs in one immutable operation. Unknown IDs are
    /// ignored and remaining contacts are returned as clones.
    /// </summary>
    public (List<Contact> Contacts, int RemovedCount) DeleteContacts(
        IReadOnlyList<Contact> existing,
        IEnumerable<string> idsToDelete)
    {
        ArgumentNullException.ThrowIfNull(existing);
        ArgumentNullException.ThrowIfNull(idsToDelete);

        var ids = idsToDelete
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var removedCount = existing.Count(contact => ids.Contains(contact.Id));
        var updated = existing
            .Where(contact => !ids.Contains(contact.Id))
            .Select(contact => contact.Clone())
            .ToList();

        return (updated, removedCount);
    }

    public ContactMutationResult PrepareDelete(
        IEnumerable<Contact> existingContacts,
        string selectedContactId,
        string deletedContactName)
    {
        ArgumentNullException.ThrowIfNull(existingContacts);
        ArgumentException.ThrowIfNullOrWhiteSpace(selectedContactId);

        var workingCopy = existingContacts
            .Where(contact => contact.Id != selectedContactId)
            .Select(contact => contact.Clone())
            .ToList();

        return new ContactMutationResult(
            workingCopy,
            SelectedContactId: null,
            $"Deleted {deletedContactName}.");
    }

    public ContactImportPlan PrepareCsvImport(
        IEnumerable<Contact> existingContacts,
        CsvImportResult importResult)
    {
        ArgumentNullException.ThrowIfNull(importResult);
        return PrepareImport(
            existingContacts,
            importResult.Contacts,
            importResult.SkippedInvalidRows,
            importResult.SkippedBlankRows);
    }

    public ContactImportPlan PrepareVCardImport(
        IEnumerable<Contact> existingContacts,
        VCardImportResult importResult)
    {
        ArgumentNullException.ThrowIfNull(importResult);
        return PrepareImport(
            existingContacts,
            importResult.Contacts,
            invalidRowCount: 0,
            blankRowCount: importResult.SkippedCount);
    }

    /// <summary>
    /// Runs contacts from any import format through the same ID assignment,
    /// duplicate detection, review and merge pipeline.
    /// </summary>
    public ContactImportPlan PrepareImport(
        IEnumerable<Contact> existingContacts,
        IEnumerable<Contact> importedContacts,
        int invalidRowCount = 0,
        int blankRowCount = 0)
    {
        ArgumentNullException.ThrowIfNull(existingContacts);
        ArgumentNullException.ThrowIfNull(importedContacts);

        var existing = existingContacts
            .Select(contact => contact.Clone())
            .ToList();

        var imported = importedContacts
            .Select(contact => contact.Clone())
            .ToList();

        // Retain unique imported IDs; generate an ID where one is empty or
        // already used by an existing/earlier imported contact.
        var usedIds = new HashSet<string>(
            existing.Select(contact => contact.Id),
            StringComparer.OrdinalIgnoreCase);

        foreach (var contact in imported)
        {
            var importedId = contact.Id.Trim();

            if (string.IsNullOrWhiteSpace(importedId) ||
                !usedIds.Add(importedId))
            {
                contact.Id = ExcelService.GenerateId(usedIds);
            }
            else
            {
                contact.Id = importedId;
            }
        }

        // A possible duplicate is compared against the existing workbook and
        // earlier imported contacts that were not themselves duplicates.
        var comparisonContacts = existing.ToList();
        var duplicateDetails = new List<ContactImportDuplicate>();

        foreach (var contact in imported)
        {
            var matches = _duplicateService.FindPotentialDuplicates(
                contact,
                comparisonContacts);

            if (matches.Count > 0)
            {
                duplicateDetails.Add(
                    new ContactImportDuplicate(contact, matches));
            }
            else
            {
                comparisonContacts.Add(contact);
            }
        }

        return new ContactImportPlan(
            imported,
            duplicateDetails,
            Math.Max(0, invalidRowCount),
            Math.Max(0, blankRowCount));
    }

    private static List<Contact> CloneContacts(
        IEnumerable<Contact> contacts)
    {
        return contacts
            .Select(contact => contact.Clone())
            .ToList();
    }
}
