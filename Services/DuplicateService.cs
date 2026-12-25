using System.Globalization;
using System.Text;
using Kith.Helpers;
using Kith.Models;

namespace Kith.Services;

public sealed class DuplicateService
{
    private const double SimilarNameThreshold = 0.88;

    public IReadOnlyList<DuplicateContactMatch> FindPotentialDuplicates(
        Contact candidate,
        IEnumerable<Contact> contactsToCompare,
        string? excludeContactId = null)
    {
        var matches = new List<DuplicateContactMatch>();

        var candidatePhones = GetNormalizedPhones(candidate);
        var candidateEmail = NormalizeEmail(candidate.Email);
        var candidateName = NormalizeName(candidate.FullName);

        foreach (var existing in contactsToCompare)
        {
            if (!string.IsNullOrWhiteSpace(excludeContactId) &&
                string.Equals(
                    existing.Id,
                    excludeContactId,
                    StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var reasons = new List<string>();

            var existingPhones = GetNormalizedPhones(existing);

            if (candidatePhones.Overlaps(existingPhones))
            {
                reasons.Add("Phone number matches");
            }

            var existingEmail = NormalizeEmail(existing.Email);

            if (!string.IsNullOrWhiteSpace(candidateEmail) &&
                string.Equals(
                    candidateEmail,
                    existingEmail,
                    StringComparison.OrdinalIgnoreCase))
            {
                reasons.Add("Email address matches");
            }

            var existingName = NormalizeName(existing.FullName);

            if (!string.IsNullOrWhiteSpace(candidateName) &&
                !string.IsNullOrWhiteSpace(existingName))
            {
                var similarity = CalculateNameSimilarity(
                    candidateName,
                    existingName);

                if (similarity >= SimilarNameThreshold)
                {
                    if (similarity >= 0.999)
                    {
                        reasons.Add("Name matches exactly");
                    }
                    else
                    {
                        reasons.Add(
                            $"Name is similar ({similarity:P0} match)");
                    }
                }
            }

            if (reasons.Count > 0)
            {
                matches.Add(
                    new DuplicateContactMatch(existing, reasons));
            }
        }

        return matches
            .OrderByDescending(m =>
                m.Reasons.Any(r =>
                    r.StartsWith("Phone", StringComparison.Ordinal) ||
                    r.StartsWith("Email", StringComparison.Ordinal)))
            .ThenBy(
                m => m.ExistingContact.FullName,
                StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static string NormalizePhone(string? rawPhone)
    {
        var digits = PhoneHelper.DigitsOnly(rawPhone);

        if (string.IsNullOrWhiteSpace(digits))
            return string.Empty;

        if (digits.Length == 13 && digits.StartsWith("091"))
        {
            digits = digits[3..];
        }
        else if (digits.Length == 12 && digits.StartsWith("91"))
        {
            digits = digits[2..];
        }
        else if (digits.Length == 11 && digits.StartsWith('0'))
        {
            digits = digits[1..];
        }

        return digits.Length >= 7 ? digits : string.Empty;
    }

    public static string NormalizeEmail(string? email)
    {
        return (email ?? string.Empty).Trim();
    }

    public static string NormalizeName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return string.Empty;

        var decomposed = name
            .Trim()
            .Normalize(NormalizationForm.FormD);

        var builder = new StringBuilder();

        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) ==
                UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(character))
            {
                builder.Append(char.ToUpperInvariant(character));
            }
        }

        return builder.ToString();
    }

    public static double CalculateNameSimilarity(string left, string right)
    {
        var maximumLength = Math.Max(left.Length, right.Length);

        if (maximumLength == 0)
            return 1.0;

        var distance = CalculateLevenshteinDistance(left, right);

        return 1.0 - (double)distance / maximumLength;
    }

    private static HashSet<string> GetNormalizedPhones(Contact contact)
    {
        var numbers = new HashSet<string>(StringComparer.Ordinal);

        AddNormalizedPhone(numbers, contact.PhonePrimary);
        AddNormalizedPhone(numbers, contact.PhoneSecondary);

        return numbers;
    }

    private static void AddNormalizedPhone(
        HashSet<string> numbers,
        string? rawPhone)
    {
        var normalized = NormalizePhone(rawPhone);

        if (!string.IsNullOrWhiteSpace(normalized))
            numbers.Add(normalized);
    }

    private static int CalculateLevenshteinDistance(
        string left,
        string right)
    {
        if (left.Length == 0)
            return right.Length;

        if (right.Length == 0)
            return left.Length;

        var previous = Enumerable.Range(
            0,
            right.Length + 1).ToArray();

        var current = new int[right.Length + 1];

        for (var i = 1; i <= left.Length; i++)
        {
            current[0] = i;

            for (var j = 1; j <= right.Length; j++)
            {
                var substitutionCost =
                    left[i - 1] == right[j - 1] ? 0 : 1;

                current[j] = Math.Min(
                    Math.Min(
                        current[j - 1] + 1,
                        previous[j] + 1),
                    previous[j - 1] + substitutionCost);
            }

            (previous, current) = (current, previous);
        }

        return previous[right.Length];
    }
}