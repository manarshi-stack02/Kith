using Kith.Helpers;
using Kith.Models;

namespace Kith.Services;

/// <summary>
/// A single proposed phone-number change. Items are selected by default so
/// the maintenance preview is ready to apply, but the user can uncheck any
/// individual number before confirming.
/// </summary>
public sealed record PhoneNormalizationItem(
    string ContactId,
    string FullName,
    string FieldName,
    string OldValue,
    string NewValue)
{
    public bool IsSelected { get; set; } = true;

    public string DisplayText =>
        $"{FullName} · {FieldName} · {OldValue} → {NewValue}";
}

/// <summary>
/// Builds a non-mutating preview of eligible Indian mobile number changes and
/// applies only the explicitly selected, still-matching preview entries.
/// </summary>
public sealed class PhoneNormalizationService
{
    public IReadOnlyList<PhoneNormalizationItem> BuildPreview(
        IEnumerable<Contact> contacts)
    {
        ArgumentNullException.ThrowIfNull(contacts);

        var preview = new List<PhoneNormalizationItem>();

        foreach (var contact in contacts)
        {
            AddIfChanged(preview, contact, "Primary", contact.PhonePrimary);
            AddIfChanged(preview, contact, "Secondary", contact.PhoneSecondary);
        }

        return preview;
    }

    public List<Contact> ApplyChanges(
        IEnumerable<Contact> contacts,
        IEnumerable<PhoneNormalizationItem> selectedChanges)
    {
        ArgumentNullException.ThrowIfNull(contacts);
        ArgumentNullException.ThrowIfNull(selectedChanges);

        var changesByContact = selectedChanges
            .Where(change => change.IsSelected &&
                             !string.Equals(
                                 change.OldValue,
                                 change.NewValue,
                                 StringComparison.Ordinal))
            .GroupBy(change => change.ContactId, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.ToList(),
                StringComparer.Ordinal);

        var result = new List<Contact>();

        foreach (var source in contacts)
        {
            var contact = source.Clone();
            var modified = false;

            if (changesByContact.TryGetValue(contact.Id, out var changes))
            {
                foreach (var change in changes)
                {
                    if (string.Equals(change.FieldName, "Primary", StringComparison.Ordinal) &&
                        string.Equals(contact.PhonePrimary, change.OldValue, StringComparison.Ordinal))
                    {
                        contact.PhonePrimary = change.NewValue;
                        modified = true;
                    }
                    else if (string.Equals(change.FieldName, "Secondary", StringComparison.Ordinal) &&
                             string.Equals(contact.PhoneSecondary, change.OldValue, StringComparison.Ordinal))
                    {
                        contact.PhoneSecondary = change.NewValue;
                        modified = true;
                    }
                }
            }

            if (modified)
                contact.LastUpdated = DateTime.Now;

            result.Add(contact);
        }

        return result;
    }

    private static void AddIfChanged(
        ICollection<PhoneNormalizationItem> preview,
        Contact contact,
        string fieldName,
        string? oldValue)
    {
        var newValue = PhoneHelper.NormalizeIndianMobile(oldValue);
        var original = oldValue ?? string.Empty;

        if (!string.Equals(newValue, original, StringComparison.Ordinal))
        {
            preview.Add(new PhoneNormalizationItem(
                contact.Id,
                contact.FullName,
                fieldName,
                original,
                newValue));
        }
    }
}
