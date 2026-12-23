namespace LocalExcelContacts.Helpers;

public static class PhoneHelper
{
    public static string DigitsOnly(string? rawPhone)
    {
        if (string.IsNullOrWhiteSpace(rawPhone)) return string.Empty;
        return new string(rawPhone.Where(char.IsDigit).ToArray());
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
