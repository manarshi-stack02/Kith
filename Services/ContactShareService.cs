using Kith.Models;

namespace Kith.Services;

/// <summary>
/// Formats contacts for clipboard sharing. This service is UI-independent
/// and intentionally omits every blank field rather than emitting empty labels.
/// </summary>
public sealed class ContactShareService
{
    public string FormatContact(Contact contact, ContactShareFormat format)
    {
        ArgumentNullException.ThrowIfNull(contact);

        return format switch
        {
            ContactShareFormat.FormattedCard => FormatCard(contact, includeNotes: false),
            ContactShareFormat.NameAndPhone => FormatNameAndPhone(contact),
            ContactShareFormat.CompactOneLiner => FormatCompact(contact),
            ContactShareFormat.FullDetails => FormatCard(contact, includeNotes: true),
            _ => FormatCard(contact, includeNotes: false)
        };
    }

    public string FormatContacts(
        IEnumerable<Contact> contacts,
        ContactShareFormat format)
    {
        ArgumentNullException.ThrowIfNull(contacts);

        var formatted = contacts
            .Where(contact => contact is not null)
            .Select(contact => FormatContact(contact, format))
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .ToList();

        if (formatted.Count == 0)
            return string.Empty;

        return format is ContactShareFormat.FormattedCard or ContactShareFormat.FullDetails
            ? string.Join("\r\n---\r\n", formatted)
            : string.Join("\r\n", formatted);
    }

    private static string FormatCard(Contact contact, bool includeNotes)
    {
        var lines = new List<string>();
        AddValue(lines, contact.FullName);

        var roleParts = new[] { Clean(contact.Category), Clean(contact.Company) }
            .Where(value => value.Length > 0)
            .ToList();
        if (roleParts.Count > 0)
        {
            var role = roleParts.Count == 1
                ? roleParts[0]
                : string.Join(" · ", roleParts);
            lines.Add($"Role: {role}");
        }

        AddLabel(lines, "Phone", contact.PhonePrimary);
        AddLabel(lines, "Alt Phone", contact.PhoneSecondary);
        AddLabel(lines, "Email", contact.Email);
        AddLabel(lines, "Address", contact.Address);

        if (includeNotes)
            AddLabel(lines, "Notes", contact.Notes);

        return string.Join("\r\n", lines);
    }

    private static string FormatNameAndPhone(Contact contact)
    {
        var phones = new[] { Clean(contact.PhonePrimary), Clean(contact.PhoneSecondary) }
            .Where(value => value.Length > 0)
            .ToList();

        var fallback = phones.Count > 0
            ? string.Join(" / ", phones)
            : Clean(contact.Email);

        var name = Clean(contact.FullName);
        if (name.Length == 0)
            return fallback;

        return fallback.Length == 0 ? name : $"{name}: {fallback}";
    }

    private static string FormatCompact(Contact contact)
    {
        var name = Clean(contact.FullName);
        var roleParts = new[] { Clean(contact.Category), Clean(contact.Company) }
            .Where(value => value.Length > 0)
            .ToList();

        if (name.Length > 0 && roleParts.Count > 0)
            name += $" ({string.Join(", ", roleParts)})";

        var parts = new List<string>();
        if (name.Length > 0)
            parts.Add(name);

        var preferredPhone = !string.IsNullOrWhiteSpace(contact.PhonePrimary)
            ? Clean(contact.PhonePrimary)
            : Clean(contact.PhoneSecondary);
        if (preferredPhone.Length > 0)
            parts.Add(preferredPhone);
        if (!string.IsNullOrWhiteSpace(contact.Email))
            parts.Add(Clean(contact.Email));

        return string.Join(" | ", parts);
    }

    private static void AddLabel(ICollection<string> lines, string label, string? value)
    {
        var clean = Clean(value);
        if (clean.Length > 0)
            lines.Add($"{label}: {clean}");
    }

    private static void AddValue(ICollection<string> lines, string? value)
    {
        var clean = Clean(value);
        if (clean.Length > 0)
            lines.Add(clean);
    }

    private static string Clean(string? value) => value?.Trim() ?? string.Empty;
}
