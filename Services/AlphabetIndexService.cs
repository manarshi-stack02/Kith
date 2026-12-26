using System.Text;
using Kith.Models;

namespace Kith.Services;

/// <summary>
/// Provides the shared A-Z plus # contact ordering and index buckets.
/// This service intentionally has no WPF dependencies.
/// </summary>
public sealed class AlphabetIndexService
{
    public static readonly IReadOnlyList<string> AllKeys = Array.AsReadOnly<string>(
    [
        "A", "B", "C", "D", "E", "F", "G", "H", "I",
        "J", "K", "L", "M", "N", "O", "P", "Q", "R",
        "S", "T", "U", "V", "W", "X", "Y", "Z", "#"
    ]);

    /// <summary>
    /// Returns the first Latin A-Z letter for a name, or # for digits,
    /// punctuation, empty names, and non-Latin initial characters.
    /// Accented Latin letters are decomposed so their base letter is used.
    /// </summary>
    public string GetIndexKey(string? fullName)
    {
        var trimmed = fullName?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return "#";

        string normalized;
        try
        {
            normalized = trimmed.Normalize(NormalizationForm.FormD);
        }
        catch (ArgumentException)
        {
            return "#";
        }

        var first = char.ToUpperInvariant(normalized[0]);

        return first is >= 'A' and <= 'Z'
            ? first.ToString()
            : "#";
    }

    /// <summary>Returns the A-Z bucket position (0-25), or 26 for #.</summary>
    public int GetBucketOrder(string indexKey)
    {
        if (!string.IsNullOrWhiteSpace(indexKey))
        {
            var key = indexKey.Trim().ToUpperInvariant();
            if (key.Length == 1 && key[0] is >= 'A' and <= 'Z')
                return key[0] - 'A';
        }

        return 26;
    }

    /// <summary>
    /// Sorts by A-Z/# bucket, then trimmed name, primary phone, and ID.
    /// </summary>
    public List<Contact> SortAlphabetically(IEnumerable<Contact> contacts)
    {
        ArgumentNullException.ThrowIfNull(contacts);

        return contacts
            .OrderBy(contact => GetBucketOrder(GetIndexKey(contact.FullName)))
            .ThenBy(contact => contact.FullName?.Trim(), StringComparer.OrdinalIgnoreCase)
            .ThenBy(contact => contact.PhonePrimary, StringComparer.OrdinalIgnoreCase)
            .ThenBy(contact => contact.Id, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Builds all 27 buckets for the supplied visible contacts.</summary>
    public IReadOnlyList<AlphabetIndexItem> BuildIndex(IEnumerable<Contact> visibleContacts)
    {
        ArgumentNullException.ThrowIfNull(visibleContacts);

        var counts = new int[AllKeys.Count];
        foreach (var contact in visibleContacts)
            counts[GetBucketOrder(GetIndexKey(contact.FullName))]++;

        return AllKeys
            .Select((key, index) => new AlphabetIndexItem(
                key,
                counts[index],
                counts[index] > 0))
            .ToArray();
    }
}
