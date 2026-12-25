using System.IO;
using System.Globalization;
using System.Text;
using Kith.Models;

namespace Kith.Services;

public sealed record VCardImportResult(
    IReadOnlyList<Contact> Contacts,
    int SkippedCount,
    IReadOnlyList<string> Warnings);

/// <summary>
/// Reads and writes the interoperable vCard 3.0 contact format. The parser
/// also accepts common 2.1/4.0 variations produced by phone contact apps.
/// </summary>
public sealed class VCardService
{
    private const int QrPayloadBudgetBytes = 750;
    private static readonly UTF8Encoding Utf8WithoutBom = new(false);
    private static readonly ProfilePhotoService PhotoService = new();

    public string SerializeContact(Contact contact)
    {
        ArgumentNullException.ThrowIfNull(contact);
        return SerializeContact(contact, includePhoto: true);
    }

    private string SerializeContact(Contact contact, bool includePhoto)
    {
        var lines = new List<string> { "BEGIN:VCARD", "VERSION:3.0" };

        AddTextLine(lines, "UID", contact.Id);

        if (!string.IsNullOrWhiteSpace(contact.FullName))
        {
            AddTextLine(lines, "FN", contact.FullName);

            var nameParts = contact.FullName
                .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var family = nameParts.Length == 0 ? string.Empty : nameParts[^1];
            var given = nameParts.Length <= 1
                ? string.Empty
                : string.Join(' ', nameParts[..^1]);

            lines.Add($"N:{EscapeText(family)};{EscapeText(given)};;;");
        }

        AddPhoneLine(lines, contact.PhonePrimary, "CELL,VOICE");
        AddPhoneLine(lines, contact.PhoneSecondary, "HOME,VOICE");
        AddTextLine(lines, "EMAIL;TYPE=INTERNET", contact.Email);
        AddTextLine(lines, "ORG", contact.Company);

        // Store the existing free-form address in the ADR street component.
        // This preserves it as a single display string on import.
        if (!string.IsNullOrWhiteSpace(contact.Address))
            lines.Add($"ADR;TYPE=HOME:;;{EscapeText(contact.Address)};;;;");

        AddTextLine(lines, "CATEGORIES", contact.Category);
        AddTextLine(lines, "NOTE", contact.Notes);

        if (includePhoto && contact.HasPhoto)
            lines.Add($"PHOTO;ENCODING=b;TYPE=JPEG:{contact.PhotoBase64}");

        lines.Add(
            "REV:" + contact.LastUpdated.ToUniversalTime().ToString(
                "yyyy-MM-dd'T'HH:mm:ss'Z'",
                CultureInfo.InvariantCulture));

        lines.Add("END:VCARD");
        return string.Join("\r\n", lines.Select(FoldLine));
    }

    public string SerializeContacts(IEnumerable<Contact> contacts)
    {
        ArgumentNullException.ThrowIfNull(contacts);
        return string.Join(
            "\r\n",
            contacts.Select(SerializeContact));
    }

    public void ExportToFile(string filePath, IEnumerable<Contact> contacts)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(contacts);

        var fullPath = Path.GetFullPath(filePath);
        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new ArgumentException("Invalid vCard export path.", nameof(filePath));
        Directory.CreateDirectory(directory);

        var payload = SerializeContacts(contacts);
        if (payload.Length > 0)
            payload += "\r\n";

        var temporaryPath = Path.Combine(
            directory,
            $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");

        try
        {
            File.WriteAllText(temporaryPath, payload, Utf8WithoutBom);
            File.Move(temporaryPath, fullPath, overwrite: true);
        }
        finally
        {
            try
            {
                if (File.Exists(temporaryPath))
                    File.Delete(temporaryPath);
            }
            catch
            {
                // A failed temporary-file cleanup must not hide an export result.
            }
        }
    }

    /// <summary>
    /// Builds a compact vCard for QR sharing. Notes are shortened or omitted
    /// first; the core contact fields are retained and shortened only when
    /// the other fields alone exceed the QR payload budget.
    /// </summary>
    public string BuildQrVCardPayload(Contact contact)
    {
        ArgumentNullException.ThrowIfNull(contact);

        var compact = contact.Clone();
        var fullPayload = SerializeContact(compact, includePhoto: false);
        if (Encoding.UTF8.GetByteCount(fullPayload) <= QrPayloadBudgetBytes)
            return fullPayload;

        // Notes and metadata are optional in a QR share card. Keep the
        // requested core contact properties intact wherever possible.
        compact.Notes = string.Empty;
        compact.Category = string.Empty;
        compact.Id = string.Empty;

        TrimCoreFieldsToBudget(compact);

        if (!string.IsNullOrWhiteSpace(contact.Notes))
        {
            compact.Notes = contact.Notes;
            if (Encoding.UTF8.GetByteCount(SerializeContact(compact, includePhoto: false)) > QrPayloadBudgetBytes)
            {
                var runes = contact.Notes.EnumerateRunes()
                    .Select(rune => rune.ToString())
                    .ToArray();
                var low = 0;
                var high = runes.Length;
                var best = 0;

                while (low <= high)
                {
                    var middle = low + ((high - low) / 2);
                    compact.Notes = string.Concat(runes.Take(middle));
                    if (Encoding.UTF8.GetByteCount(SerializeContact(compact, includePhoto: false)) <= QrPayloadBudgetBytes)
                    {
                        best = middle;
                        low = middle + 1;
                    }
                    else
                    {
                        high = middle - 1;
                    }
                }

                compact.Notes = best == 0
                    ? string.Empty
                    : string.Concat(runes.Take(best));
            }
        }

        return SerializeContact(compact, includePhoto: false);
    }

    private static void TrimCoreFieldsToBudget(Contact contact)
    {
        var fields = new (Func<Contact, string> Get, Action<Contact, string> Set)[]
        {
            (c => c.Address, (c, value) => c.Address = value),
            (c => c.Company, (c, value) => c.Company = value),
            (c => c.Email, (c, value) => c.Email = value),
            (c => c.PhoneSecondary, (c, value) => c.PhoneSecondary = value),
            (c => c.PhonePrimary, (c, value) => c.PhonePrimary = value),
            (c => c.FullName, (c, value) => c.FullName = value)
        };

        while (Encoding.UTF8.GetByteCount(SerializeForBudget(contact)) > QrPayloadBudgetBytes)
        {
            var candidate = fields
                .Select(field => new
                {
                    field.Get,
                    field.Set,
                    Value = field.Get(contact),
                    Runes = field.Get(contact).EnumerateRunes()
                        .Select(rune => rune.ToString()).ToArray()
                })
                .Where(field => field.Runes.Length > 1)
                .OrderByDescending(field => Encoding.UTF8.GetByteCount(field.Value))
                .FirstOrDefault();

            if (candidate is null)
                break;

            var reducedLength = Math.Max(1, candidate.Runes.Length -
                Math.Max(1, candidate.Runes.Length / 8));
            candidate.Set(
                contact,
                string.Concat(candidate.Runes.Take(reducedLength)));
        }
    }

    private static string SerializeForBudget(Contact contact) =>
        new VCardService().SerializeContact(contact, includePhoto: false);

    public VCardImportResult ImportFromFile(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        if (!File.Exists(filePath))
            throw new FileNotFoundException("vCard file was not found.", filePath);

        using var reader = new StreamReader(
            filePath,
            Encoding.UTF8,
            detectEncodingFromByteOrderMarks: true);

        return Parse(reader.ReadToEnd());
    }

    public VCardImportResult Parse(string content)
    {
        ArgumentNullException.ThrowIfNull(content);

        if (string.IsNullOrWhiteSpace(content))
            return new VCardImportResult(
                Array.Empty<Contact>(),
                0,
                ["The selected vCard file is empty."]);

        var logicalLines = BuildLogicalLines(content);
        var cards = new List<List<VCardProperty>>();
        var warnings = new List<string>();
        List<VCardProperty>? currentCard = null;
        var sawBegin = false;

        foreach (var rawLine in logicalLines)
        {
            var line = rawLine.TrimEnd();
            if (line.Length == 0)
                continue;

            if (line.Equals("BEGIN:VCARD", StringComparison.OrdinalIgnoreCase))
            {
                sawBegin = true;
                if (currentCard is not null)
                {
                    cards.Add(currentCard);
                    warnings.Add("A vCard entry was missing END:VCARD; it was recovered.");
                }

                currentCard = [];
                continue;
            }

            if (line.Equals("END:VCARD", StringComparison.OrdinalIgnoreCase))
            {
                if (currentCard is not null)
                {
                    cards.Add(currentCard);
                    currentCard = null;
                }
                else
                {
                    warnings.Add("An END:VCARD line without a matching BEGIN:VCARD was ignored.");
                }

                continue;
            }

            // Some older exports contain a single property block without the
            // BEGIN/END wrapper. Treat it as one recoverable contact.
            currentCard ??= [];
            if (TryParseProperty(line, out var property))
                currentCard.Add(property);
            else
                warnings.Add("A malformed vCard property line was ignored.");
        }

        if (currentCard is not null)
        {
            cards.Add(currentCard);
            if (sawBegin)
                warnings.Add("The final vCard entry was missing END:VCARD; it was recovered.");
        }

        var contacts = new List<Contact>();
        var skipped = 0;

        foreach (var card in cards)
        {
            var parsed = ParseCard(card);
            if (parsed is null)
            {
                skipped++;
                continue;
            }

            contacts.Add(parsed);
        }

        if (skipped > 0)
            warnings.Add($"Skipped {skipped} empty vCard entr{(skipped == 1 ? "y" : "ies")}.");

        if (cards.Count == 0 && warnings.Count == 0)
            warnings.Add("No vCard entries were found.");

        return new VCardImportResult(contacts, skipped, warnings);
    }

    private static Contact? ParseCard(IReadOnlyList<VCardProperty> properties)
    {
        string FirstValue(string name)
        {
            var property = properties.FirstOrDefault(p =>
                p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            return property is null ? string.Empty : DecodeValue(property);
        }

        var fullName = FirstValue("FN");
        if (string.IsNullOrWhiteSpace(fullName))
        {
            var structuredName = properties.FirstOrDefault(p =>
                p.Name.Equals("N", StringComparison.OrdinalIgnoreCase));
            if (structuredName is not null)
                fullName = FormatStructuredName(DecodeRawValue(structuredName));
        }

        var phoneNumbers = properties
            .Where(p => p.Name.Equals("TEL", StringComparison.OrdinalIgnoreCase))
            .Select(DecodeValue)
            .Select(value => value.StartsWith("tel:", StringComparison.OrdinalIgnoreCase)
                ? value[4..].Trim()
                : value.Trim())
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var email = FirstValue("EMAIL");
        var company = string.Empty;
        var org = properties.FirstOrDefault(p =>
            p.Name.Equals("ORG", StringComparison.OrdinalIgnoreCase));
        if (org is not null)
        {
            var orgComponents = SplitEscaped(DecodeRawValue(org), ';');
            company = UnescapeText(orgComponents.FirstOrDefault() ?? string.Empty);
        }

        var address = string.Empty;
        var adr = properties.FirstOrDefault(p =>
            p.Name.Equals("ADR", StringComparison.OrdinalIgnoreCase));
        if (adr is not null)
            address = FormatAddress(DecodeRawValue(adr));

        var category = FirstValue("CATEGORIES");
        var notes = properties
            .Where(p => p.Name.Equals("NOTE", StringComparison.OrdinalIgnoreCase))
            .Select(DecodeValue)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .ToList();

        if (phoneNumbers.Count > 2)
        {
            notes.Add("Additional phone numbers: " +
                string.Join(", ", phoneNumbers.Skip(2)));
        }

        var photoBase64 = string.Empty;
        var photoProperty = properties.FirstOrDefault(p =>
            p.Name.Equals("PHOTO", StringComparison.OrdinalIgnoreCase));
        if (photoProperty is not null)
        {
            try
            {
                var encodedPhoto = DecodeRawValue(photoProperty).Trim();
                var hasBase64Encoding =
                    photoProperty.Parameters.TryGetValue("ENCODING", out var photoEncoding) &&
                    (photoEncoding.Equals("b", StringComparison.OrdinalIgnoreCase) ||
                     photoEncoding.Equals("BASE64", StringComparison.OrdinalIgnoreCase));

                if (encodedPhoto.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                {
                    var comma = encodedPhoto.IndexOf(',');
                    if (comma < 0 ||
                        !encodedPhoto[..comma].Contains(";base64", StringComparison.OrdinalIgnoreCase))
                    {
                        throw new FormatException("The vCard photo data URI is not base64 encoded.");
                    }

                    encodedPhoto = encodedPhoto[(comma + 1)..];
                    hasBase64Encoding = true;
                }

                if (hasBase64Encoding)
                {
                    var photoBytes = Convert.FromBase64String(encodedPhoto);
                    photoBase64 = PhotoService.ProcessImageBytesToBase64(photoBytes);
                }
            }
            catch
            {
                // Contact text remains useful even when an optional photo is invalid.
                photoBase64 = string.Empty;
            }
        }

        var id = FirstValue("UID");
        var lastUpdated = ParseRevision(FirstValue("REV"));

        var isEmpty =
            string.IsNullOrWhiteSpace(fullName) &&
            phoneNumbers.Count == 0 &&
            string.IsNullOrWhiteSpace(email) &&
            string.IsNullOrWhiteSpace(company) &&
            string.IsNullOrWhiteSpace(address) &&
            string.IsNullOrWhiteSpace(category) &&
            notes.Count == 0 &&
            string.IsNullOrWhiteSpace(photoBase64);

        if (isEmpty)
            return null;

        return new Contact
        {
            Id = id,
            FullName = fullName,
            PhonePrimary = phoneNumbers.ElementAtOrDefault(0) ?? string.Empty,
            PhoneSecondary = phoneNumbers.ElementAtOrDefault(1) ?? string.Empty,
            Email = email,
            Company = company,
            Address = address,
            Category = category,
            Notes = string.Join(Environment.NewLine, notes),
            LastUpdated = lastUpdated,
            PhotoBase64 = photoBase64
        };
    }

    private static string FoldLine(string line)
    {
        var builder = new StringBuilder(line.Length + 16);
        var bytesOnLine = 0;

        foreach (var rune in line.EnumerateRunes())
        {
            var runeBytes = rune.Utf8SequenceLength;
            if (bytesOnLine + runeBytes > 75)
            {
                builder.Append("\r\n ");
                bytesOnLine = 1; // The leading continuation space is one octet.
            }

            builder.Append(rune.ToString());
            bytesOnLine += runeBytes;
        }

        return builder.ToString();
    }

    private static bool TryParseProperty(string line, out VCardProperty property)
    {
        property = null!;
        var colon = line.IndexOf(':');
        if (colon <= 0)
            return false;

        var header = line[..colon];
        var value = line[(colon + 1)..];
        var tokens = header.Split(';');
        var nameToken = tokens[0];
        var dot = nameToken.LastIndexOf('.');
        if (dot >= 0)
            nameToken = nameToken[(dot + 1)..];

        if (string.IsNullOrWhiteSpace(nameToken))
            return false;

        var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 1; index < tokens.Length; index++)
        {
            var token = tokens[index].Trim();
            var equals = token.IndexOf('=');
            if (equals > 0)
            {
                var key = token[..equals].Trim();
                var parameterValue = token[(equals + 1)..].Trim().Trim('"');
                parameters[key] = parameterValue;
            }
            else if (token.Length > 0)
            {
                // vCard 2.1 permits bare TYPE values such as TEL;CELL.
                parameters["TYPE"] = parameters.TryGetValue("TYPE", out var previous)
                    ? previous + "," + token
                    : token;
            }
        }

        property = new VCardProperty(nameToken.Trim(), parameters, value);
        return true;
    }

    private static string DecodeValue(VCardProperty property) =>
        UnescapeText(DecodeRawValue(property));

    private static string DecodeRawValue(VCardProperty property)
    {
        var value = property.Value;
        if (property.Parameters.TryGetValue("ENCODING", out var encoding) &&
            encoding.Equals("QUOTED-PRINTABLE", StringComparison.OrdinalIgnoreCase))
        {
            property.Parameters.TryGetValue("CHARSET", out var charset);
            value = DecodeQuotedPrintable(value, charset);
        }

        return value;
    }

    private static string DecodeQuotedPrintable(string value, string? charset)
    {
        using var bytes = new MemoryStream();
        Span<byte> buffer = stackalloc byte[4];

        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] == '=' &&
                index + 2 < value.Length &&
                byte.TryParse(
                    value.AsSpan(index + 1, 2),
                    NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture,
                    out var decoded))
            {
                bytes.WriteByte(decoded);
                index += 2;
                continue;
            }

            var rune = char.IsHighSurrogate(value[index]) &&
                       index + 1 < value.Length &&
                       char.IsLowSurrogate(value[index + 1])
                ? new Rune(value[index], value[++index])
                : new Rune(value[index]);

            var length = rune.EncodeToUtf8(buffer);
            bytes.Write(buffer[..length]);
        }

        var data = bytes.ToArray();
        if (string.Equals(charset, "ISO-8859-1", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(charset, "LATIN1", StringComparison.OrdinalIgnoreCase))
        {
            return Encoding.Latin1.GetString(data);
        }

        if (string.Equals(charset, "US-ASCII", StringComparison.OrdinalIgnoreCase))
            return Encoding.ASCII.GetString(data);

        return Encoding.UTF8.GetString(data);
    }

    private static List<string> BuildLogicalLines(string content)
    {
        var physicalLines = content
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n')
            .ToList();

        var logicalLines = new List<string>();
        foreach (var line in physicalLines)
        {
            if (logicalLines.Count > 0 &&
                (line.StartsWith(' ') || line.StartsWith('\t')))
            {
                logicalLines[^1] += line[1..];
            }
            else
            {
                logicalLines.Add(line);
            }
        }

        for (var index = 0; index < logicalLines.Count; index++)
        {
            if (!IsQuotedPrintableProperty(logicalLines[index]))
                continue;

            while (logicalLines[index].EndsWith('=') && index + 1 < logicalLines.Count)
            {
                logicalLines[index] = logicalLines[index][..^1] + logicalLines[index + 1];
                logicalLines.RemoveAt(index + 1);
            }
        }

        return logicalLines;
    }

    private static bool IsQuotedPrintableProperty(string line)
    {
        var colon = line.IndexOf(':');
        return colon > 0 &&
               line[..colon].Contains("ENCODING=QUOTED-PRINTABLE", StringComparison.OrdinalIgnoreCase);
    }

    private static string FormatStructuredName(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var parts = SplitEscaped(value, ';')
            .Select(UnescapeText)
            .ToList();

        var family = parts.ElementAtOrDefault(0) ?? string.Empty;
        var given = parts.ElementAtOrDefault(1) ?? string.Empty;
        var additional = parts.ElementAtOrDefault(2) ?? string.Empty;
        var prefix = parts.ElementAtOrDefault(3) ?? string.Empty;
        var suffix = parts.ElementAtOrDefault(4) ?? string.Empty;

        return string.Join(
            " ",
            new[] { prefix, given, additional, family, suffix }
                .Where(part => !string.IsNullOrWhiteSpace(part)));
    }

    private static string FormatAddress(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var parts = SplitEscaped(value, ';')
            .Select(UnescapeText)
            .ToList();

        return string.Join(
            ", ",
            parts.Skip(2).Where(part => !string.IsNullOrWhiteSpace(part)));
    }

    private static DateTime ParseRevision(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return DateTime.Now;

        if (DateTimeOffset.TryParse(
                value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var parsed))
        {
            return parsed.UtcDateTime;
        }

        var formats = new[]
        {
            "yyyyMMdd'T'HHmmss'Z'",
            "yyyyMMdd'T'HHmmss",
            "yyyy-MM-dd'T'HH:mm:ss'Z'",
            "yyyy-MM-dd'T'HH:mm:ssK"
        };

        if (DateTime.TryParseExact(
                value,
                formats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var exact))
        {
            return DateTime.SpecifyKind(exact, DateTimeKind.Utc);
        }

        return DateTime.Now;
    }

    private static List<string> SplitEscaped(string value, char delimiter)
    {
        var parts = new List<string>();
        var builder = new StringBuilder();
        var escaped = false;

        foreach (var character in value)
        {
            if (escaped)
            {
                builder.Append('\\').Append(character);
                escaped = false;
            }
            else if (character == '\\')
            {
                escaped = true;
            }
            else if (character == delimiter)
            {
                parts.Add(builder.ToString());
                builder.Clear();
            }
            else
            {
                builder.Append(character);
            }
        }

        if (escaped)
            builder.Append('\\');

        parts.Add(builder.ToString());
        return parts;
    }

    private static string UnescapeText(string value)
    {
        var builder = new StringBuilder(value.Length);
        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] != '\\' || index + 1 >= value.Length)
            {
                builder.Append(value[index]);
                continue;
            }

            var next = value[++index];
            builder.Append(next switch
            {
                'n' or 'N' => Environment.NewLine,
                '\\' => '\\',
                ',' => ',',
                ';' => ';',
                ':' => ':',
                _ => next
            });
        }

        return builder.ToString();
    }

    private static string EscapeText(string value)
    {
        return value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Replace("\n", "\\n", StringComparison.Ordinal)
            .Replace(",", "\\,", StringComparison.Ordinal)
            .Replace(";", "\\;", StringComparison.Ordinal);
    }

    private static void AddTextLine(List<string> lines, string property, string value)
    {
        if (!string.IsNullOrWhiteSpace(value))
            lines.Add($"{property}:{EscapeText(value)}");
    }

    private static void AddPhoneLine(List<string> lines, string value, string type)
    {
        if (!string.IsNullOrWhiteSpace(value))
            lines.Add($"TEL;TYPE={type}:{EscapeText(value)}");
    }

    private sealed record VCardProperty(
        string Name,
        Dictionary<string, string> Parameters,
        string Value);
}
