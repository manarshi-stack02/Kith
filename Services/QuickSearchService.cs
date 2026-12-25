using Kith.Models;

namespace Kith.Services;

/// <summary>
/// Pure contact-value selection helpers used by the Quick Search UI.
/// </summary>
public static class QuickSearchService
{
    public static string? GetBestCopyableValue(Contact? contact)
    {
        if (contact is null)
            return null;

        if (!string.IsNullOrWhiteSpace(contact.PhonePrimary))
            return contact.PhonePrimary.Trim();

        if (!string.IsNullOrWhiteSpace(contact.PhoneSecondary))
            return contact.PhoneSecondary.Trim();

        if (!string.IsNullOrWhiteSpace(contact.Email))
            return contact.Email.Trim();

        return null;
    }

    public static string? GetBestPhone(Contact? contact)
    {
        if (contact is null)
            return null;

        if (!string.IsNullOrWhiteSpace(contact.PhonePrimary))
            return contact.PhonePrimary.Trim();

        return string.IsNullOrWhiteSpace(contact.PhoneSecondary)
            ? null
            : contact.PhoneSecondary.Trim();
    }
}
