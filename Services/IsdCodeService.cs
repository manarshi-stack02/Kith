using System.IO;
using System.Reflection;
using System.Text.Json;
using Kith.Models;

namespace Kith.Services;

/// <summary>
/// Reads the complete embedded country calling-code catalogue once per process.
/// This service is intentionally independent of WPF.
/// </summary>
public sealed class IsdCodeService
{
    private static readonly Lazy<IReadOnlyList<IsdCodeEntry>> CachedCodes =
        new(LoadCodes, LazyThreadSafetyMode.ExecutionAndPublication);

    public IReadOnlyList<IsdCodeEntry> AllCodes => CachedCodes.Value;

    public IsdCodeEntry DefaultEntry =>
        FindByIso2("IN") ??
        throw new InvalidOperationException("The embedded ISD catalogue does not contain India (+91).");

    public IsdCodeEntry? FindByIso2(string iso2)
    {
        if (string.IsNullOrWhiteSpace(iso2))
            return null;

        return AllCodes.FirstOrDefault(entry =>
            string.Equals(entry.Iso2, iso2.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    public IsdCodeEntry? FindByDialCode(string dialCode)
    {
        var digits = DigitsOnly(dialCode);
        if (digits.Length == 0)
            return null;

        return AllCodes
            .Where(entry => DigitsOnly(entry.DialCode) == digits)
            .OrderBy(entry => SharedCodePreference(entry, digits))
            .ThenBy(entry => entry.Country, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
    }

    public IReadOnlyList<IsdCodeEntry> Search(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
            return AllCodes;

        var trimmed = query.Trim();
        var digits = DigitsOnly(trimmed);

        return AllCodes
            .Select(entry => new
            {
                Entry = entry,
                Rank = string.Equals(entry.Iso2, trimmed, StringComparison.OrdinalIgnoreCase) ? 0
                    : string.Equals(entry.DialCode, trimmed, StringComparison.OrdinalIgnoreCase) ? 1
                    : DigitsOnly(entry.DialCode) == digits && digits.Length > 0 ? 2
                    : entry.Country.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ? 3
                    : entry.Iso2.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ? 4
                    : (digits.Length > 0 && DigitsOnly(entry.DialCode).Contains(digits, StringComparison.Ordinal)) ? 5
                    : int.MaxValue
            })
            .Where(item => item.Rank != int.MaxValue)
            .OrderBy(item => item.Rank)
            .ThenBy(item => item.Entry.Country, StringComparer.OrdinalIgnoreCase)
            .Select(item => item.Entry)
            .ToList();
    }

    private static IReadOnlyList<IsdCodeEntry> LoadCodes()
    {
        var assembly = typeof(IsdCodeService).Assembly;
        var resourceName = assembly.GetManifestResourceNames()
            .FirstOrDefault(name =>
                name.EndsWith("Assets.isd-codes.json", StringComparison.OrdinalIgnoreCase));

        if (resourceName is null)
        {
            throw new InvalidOperationException(
                "The embedded Assets/isd-codes.json resource could not be found.");
        }

        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException("The embedded ISD resource could not be opened.");

        var entries = JsonSerializer.Deserialize<List<IsdCodeEntry>>(
            stream,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        if (entries is null || entries.Count != 247)
        {
            throw new InvalidDataException(
                $"The embedded ISD catalogue must contain exactly 247 entries; found {entries?.Count ?? 0}.");
        }

        if (entries.Any(entry =>
                string.IsNullOrWhiteSpace(entry.Country) ||
                string.IsNullOrWhiteSpace(entry.Iso2) ||
                string.IsNullOrWhiteSpace(entry.DialCode) ||
                string.IsNullOrWhiteSpace(entry.DisplayLabel)))
        {
            throw new InvalidDataException("The embedded ISD catalogue contains an incomplete entry.");
        }

        if (entries.Select(entry => entry.Iso2).Distinct(StringComparer.OrdinalIgnoreCase).Count() != entries.Count)
            throw new InvalidDataException("The embedded ISD catalogue contains duplicate ISO2 codes.");

        return entries
            .OrderBy(entry => entry.Country, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    internal static string DigitsOnly(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : new string(value.Where(char.IsDigit).ToArray());

    private static int SharedCodePreference(IsdCodeEntry entry, string digits)
    {
        if (digits == "1" && entry.Iso2 == "US") return 0;
        if (digits == "7" && entry.Iso2 == "RU") return 0;
        if (digits == "44" && entry.Iso2 == "GB") return 0;
        if (digits == "61" && entry.Iso2 == "AU") return 0;
        return 1;
    }
}
