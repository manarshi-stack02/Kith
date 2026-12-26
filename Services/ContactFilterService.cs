using Kith.Helpers;
using Kith.Models;

namespace Kith.Services;

public sealed class ContactFilterService
{
    private readonly AlphabetIndexService _alphabetIndexService = new();

    public IReadOnlyList<string> BuildCategoryOptions(
        IEnumerable<Contact> contacts,
        string allCategoriesLabel)
    {
        var options = new List<string>
        {
            allCategoriesLabel
        };

        options.AddRange(
            contacts
                .Select(c => c.Category)
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(c => c, StringComparer.OrdinalIgnoreCase));

        return options;
    }

    public IEnumerable<string> GetExistingCategories(
        IEnumerable<Contact> contacts)
    {
        return contacts
            .Select(c => c.Category)
            .Where(c => !string.IsNullOrWhiteSpace(c));
    }

    public IReadOnlyList<Contact> FilterContacts(
        IEnumerable<Contact> contacts,
        string? query,
        string? selectedCategory,
        string allCategoriesLabel)
    {
        var normalizedQuery = (query ?? string.Empty).Trim();
        var category = selectedCategory ?? allCategoriesLabel;

        var filtered = contacts
            .Where(c => MatchesCategory(c, category, allCategoriesLabel))
            .Where(c => MatchesSearchQuery(c, normalizedQuery));

        return _alphabetIndexService.SortAlphabetically(filtered);
    }

    public bool MatchesCategory(
        Contact contact,
        string? selectedCategory,
        string allCategoriesLabel)
    {
        var category = selectedCategory ?? allCategoriesLabel;

        return string.Equals(
                   category,
                   allCategoriesLabel,
                   StringComparison.OrdinalIgnoreCase) ||
               string.Equals(
                   contact.Category,
                   category,
                   StringComparison.OrdinalIgnoreCase);
    }

    public bool MatchesSearchQuery(Contact contact, string? query)
    {
        var normalizedQuery = (query ?? string.Empty).Trim();

        if (string.IsNullOrEmpty(normalizedQuery))
            return true;

        var queryDigits = PhoneHelper.DigitsOnly(normalizedQuery);

        var textMatch =
            contact.FullName.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase) ||
            contact.PhonePrimary.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase) ||
            contact.PhoneSecondary.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase) ||
            contact.Email.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase) ||
            contact.Company.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase) ||
            contact.Category.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase) ||
            contact.Address.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase) ||
            contact.Notes.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase);

        if (textMatch)
            return true;

        if (queryDigits.Length >= 3)
        {
            return PhoneHelper.DigitsOnly(contact.PhonePrimary).Contains(queryDigits) ||
                   PhoneHelper.DigitsOnly(contact.PhoneSecondary).Contains(queryDigits);
        }

        return false;
    }

    public IReadOnlyList<Contact> SortContacts(IEnumerable<Contact> contacts)
    {
        return _alphabetIndexService.SortAlphabetically(contacts);
    }

    public string BuildCountSummary(int filteredCount, int totalCount)
    {
        return filteredCount == totalCount
            ? $"{totalCount} {(totalCount == 1 ? "contact" : "contacts")}"
            : $"{filteredCount} of {totalCount}";
    }
}