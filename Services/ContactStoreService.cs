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
/// An immutable-by-convention preview of a CSV import. Contacts are copied
/// from CsvImportResult so ID assignment and merge preparation do not mutate
/// the parser's result or the current in-memory database.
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
/// Prepares contact mutations and CSV merge plans without performing UI,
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
        replacement.LastUpdated = timestamp ?? DateTime.Now;
        workingCopy[index] = replacement;

        return new ContactMutationResult(
            workingCopy,
            replacement.Id,
            $"Updated {replacement.FullName}.");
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
        ArgumentNullException.ThrowIfNull(existingContacts);
        ArgumentNullException.ThrowIfNull(importResult);

        var existing = existingContacts
            .Select(contact => contact.Clone())
            .ToList();

        var importedContacts = importResult.Contacts
            .Select(contact => contact.Clone())
            .ToList();

        // Preserve current CSV import behaviour: retain unique imported IDs;
        // generate an ID where one is empty or already used by existing/earlier
        // imported contacts.
        var usedIds = new HashSet<string>(
            existing.Select(contact => contact.Id),
            StringComparer.OrdinalIgnoreCase);

        foreach (var contact in importedContacts)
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

        // Check against the database and earlier non-duplicate CSV rows.
        // A row identified as a duplicate is not added to the comparison set,
        // matching the previous MainWindow implementation.
        var comparisonContacts = existing.ToList();
        var duplicateDetails = new List<ContactImportDuplicate>();

        foreach (var contact in importedContacts)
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
            importedContacts,
            duplicateDetails,
            importResult.SkippedInvalidRows,
            importResult.SkippedBlankRows);
    }

    private static List<Contact> CloneContacts(
        IEnumerable<Contact> contacts)
    {
        return contacts
            .Select(contact => contact.Clone())
            .ToList();
    }
}
