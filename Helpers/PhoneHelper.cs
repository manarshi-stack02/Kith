namespace Kith.Helpers;

public static class PhoneHelper
{
    public static string DigitsOnly(string? rawPhone)
    {
        if (string.IsNullOrWhiteSpace(rawPhone)) return string.Empty;
        return new string(rawPhone.Where(char.IsDigit).ToArray());
    }


    /// <summary>
    /// Formats only recognizable Indian mobile numbers. Indian STD landlines,
    /// toll-free/short numbers, international numbers and ambiguous inputs
    /// are returned unchanged (apart from outer whitespace).
    /// </summary>
    public static string NormalizeIndianMobile(string? rawPhone)
    {
        if (string.IsNullOrWhiteSpace(rawPhone))
            return string.Empty;

        var trimmed = rawPhone.Trim();

        // Do not reinterpret alphabetic extensions or unfamiliar punctuation.
        if (trimmed.Any(character =>
                !char.IsDigit(character) &&
                !char.IsWhiteSpace(character) &&
                character is not '+' and not '-' and not '(' and not ')' and not '.'))
        {
            return trimmed;
        }

        // International prefixes are authoritative: only India is eligible.
        if (trimmed.StartsWith('+') &&
            !trimmed.StartsWith("+91", StringComparison.Ordinal))
        {
            return trimmed;
        }

        if (trimmed.StartsWith("00", StringComparison.Ordinal) &&
            !trimmed.StartsWith("0091", StringComparison.Ordinal))
        {
            return trimmed;
        }

        // A plus is valid only as the first character.
        if (trimmed.IndexOf('+', 1) >= 0)
            return trimmed;

        var digits = DigitsOnly(trimmed);
        string? subscriber = null;

        if (trimmed.StartsWith("+91", StringComparison.Ordinal))
        {
            if (digits.Length == 12)
                subscriber = digits[2..];
        }
        else if (trimmed.StartsWith("0091", StringComparison.Ordinal))
        {
            if (digits.Length == 14)
                subscriber = digits[4..];
        }
        else if (digits.Length == 12 && digits.StartsWith("91", StringComparison.Ordinal))
        {
            subscriber = digits[2..];
        }
        else if (digits.Length == 11 && digits.StartsWith('0'))
        {
            // 080 is an explicit STD landline prefix and overlaps with the
            // mobile-leading 8 range after dropping the trunk zero.
            if (digits.StartsWith("080", StringComparison.Ordinal))
                return trimmed;

            // Trunk-zero numbers are mobile only if the following 10-digit
            // subscriber number begins with an assigned mobile range (6-9).
            // STD access prefixes such as 033, 011 and 022 therefore remain
            // unchanged because their remaining number begins with 1-5.
            subscriber = digits[1..];
        }
        else if (digits.Length == 10)
        {
            subscriber = digits;
        }

        if (subscriber is null ||
            subscriber.Length != 10 ||
            subscriber[0] is < '6' or > '9')
        {
            return trimmed;
        }

        return $"+91 {subscriber[..5]} {subscriber[5..]}";
    }

    public static string? GetWhatsAppUrl(string? rawPhone)
    {
        if (string.IsNullOrWhiteSpace(rawPhone)) return null;
        var trimmed = rawPhone.Trim();
        var hasPlus = trimmed.StartsWith('+');
        var digits = DigitsOnly(trimmed);
        if (digits.Length < 7) return null;

        if (!hasPlus)
        {
            if (digits.Length == 11 && digits.StartsWith('0')) digits = digits[1..];
            if (digits.Length == 10) digits = "91" + digits;
        }
        return $"https://wa.me/{digits}";
    }
}
