
using System.Globalization;
using System.IO;
using System.Text;
using LocalExcelContacts.Models;

namespace LocalExcelContacts.Services;

public sealed record CsvImportResult(
    List<Contact> Contacts,
    int DataRows,
    int SkippedBlankRows,
    int SkippedInvalidRows,
    IReadOnlyList<string> MappedColumns,
    IReadOnlyList<string> UnrecognizedHeaders);

public sealed class CsvService
{
    private const string TimestampFormat = "yyyy-MM-dd HH:mm:ss";

    private static readonly string[] ExportHeaders =
    [
        "ID", "FullName", "PhonePrimary", "PhoneSecondary",
        "Email", "Category", "Company", "Address", "Notes", "LastUpdated"
    ];

    private static readonly (string Field, string[] Aliases)[] MappingRules =
    [
        ("ID", ["id", "contactid"]),
        ("FullName", ["fullname", "name", "contactname", "displayname"]),
        ("PhonePrimary", [
            "phoneprimary", "primaryphone", "phone", "mobile",
            "mobileno", "mobilenumber", "phoneno", "telephone",
            "tel", "contactnumber"
        ]),
        ("PhoneSecondary", [
            "phonesecondary", "secondaryphone", "alternatephone",
            "alternatephonenumber", "secondmobile", "mobile2", "phone2"
        ]),
        ("Email", ["email", "emailaddress", "mail"]),
        ("Category", ["category", "type", "contacttype", "group"]),
        ("Company", ["company", "organization", "organisation", "employer", "business"]),
        ("Address", ["address", "fulladdress", "postaladdress"]),
        ("Notes", ["notes", "note", "remarks", "description"]),
        ("LastUpdated", ["lastupdated", "updatedat", "modifiedat", "lastmodified"])
    ];

    // ============================================================
    // CSV IMPORT
    // ============================================================

    public CsvImportResult ReadContacts(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException(
                "CSV file was not found.",
                filePath);
        }

        using var reader = new StreamReader(
            filePath,
            Encoding.UTF8,
            detectEncodingFromByteOrderMarks: true);

        var records = ParseRecords(reader);

        if (records.Count == 0)
        {
            throw new InvalidDataException(
                "The selected CSV file is empty.");
        }

        var headers = records[0]
            .Select(h => h.Trim())
            .ToList();

        var headerIndexes = new Dictionary<string, int>(
            StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < headers.Count; i++)
        {
            var normalized = NormalizeHeader(headers[i]);

            if (!string.IsNullOrWhiteSpace(normalized) &&
                !headerIndexes.ContainsKey(normalized))
            {
                headerIndexes[normalized] = i;
            }
        }

        // Automatically map known CSV column names.
        var fieldMap = new Dictionary<string, int>(
            StringComparer.OrdinalIgnoreCase);

        foreach (var rule in MappingRules)
        {
            foreach (var alias in rule.Aliases)
            {
                if (headerIndexes.TryGetValue(alias, out var column))
                {
                    fieldMap[rule.Field] = column;
                    break;
                }
            }
        }

        if (!fieldMap.ContainsKey("FullName"))
        {
            throw new InvalidDataException(
                "The CSV file must contain a contact name column.\n\n" +
                "Recognized names include FullName, Name and Contact Name.");
        }

        var mappedIndexes = fieldMap.Values.ToHashSet();

        var unrecognizedHeaders = headers
            .Where((header, index) => !mappedIndexes.Contains(index))
            .Where(h => !string.IsNullOrWhiteSpace(h))
            .ToList();

        var contacts = new List<Contact>();
        var skippedBlankRows = 0;
        var skippedInvalidRows = 0;

        for (var rowIndex = 1; rowIndex < records.Count; rowIndex++)
        {
            var row = records[rowIndex];

            if (row.All(string.IsNullOrWhiteSpace))
            {
                skippedBlankRows++;
                continue;
            }

            string GetValue(string field)
            {
                if (!fieldMap.TryGetValue(field, out var column))
                    return string.Empty;

                if (column >= row.Count)
                    return string.Empty;

                return row[column].Trim();
            }

            var fullName = GetValue("FullName");

            if (string.IsNullOrWhiteSpace(fullName))
            {
                skippedInvalidRows++;
                continue;
            }

            var lastUpdated = DateTime.Now;
            var timestamp = GetValue("LastUpdated");

            if (!string.IsNullOrWhiteSpace(timestamp))
            {
                if (!DateTime.TryParse(
                        timestamp,
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeLocal,
                        out lastUpdated) &&
                    !DateTime.TryParse(
                        timestamp,
                        CultureInfo.GetCultureInfo("en-IN"),
                        DateTimeStyles.AssumeLocal,
                        out lastUpdated))
                {
                    lastUpdated = DateTime.Now;
                }
            }

            contacts.Add(new Contact
            {
                Id = GetValue("ID"),
                FullName = fullName,
                PhonePrimary = GetValue("PhonePrimary"),
                PhoneSecondary = GetValue("PhoneSecondary"),
                Email = GetValue("Email"),
                Category = GetValue("Category"),
                Company = GetValue("Company"),
                Address = GetValue("Address"),
                Notes = GetValue("Notes"),
                LastUpdated = lastUpdated
            });
        }

        return new CsvImportResult(
            contacts,
            records.Count - 1,
            skippedBlankRows,
            skippedInvalidRows,
            fieldMap.Keys
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            unrecognizedHeaders);
    }

    // ============================================================
    // CSV EXPORT
    // ============================================================

    public void ExportContacts(
        string filePath,
        IEnumerable<Contact> contacts)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(contacts);

        var fullPath = Path.GetFullPath(filePath);
        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new ArgumentException(
                "Invalid CSV export path.",
                nameof(filePath));

        Directory.CreateDirectory(directory);

        // Write to a temporary file first. This avoids leaving
        // a partially written CSV if exporting fails.
        var temporaryPath = Path.Combine(
            directory,
            $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");

        try
        {
            using (var writer = new StreamWriter(
                temporaryPath,
                append: false,
                encoding: new UTF8Encoding(true)))
            {
                WriteRecord(writer, ExportHeaders);

                foreach (var contact in contacts.OrderBy(
                    c => c.FullName,
                    StringComparer.OrdinalIgnoreCase))
                {
                    WriteRecord(writer,
                    [
                        contact.Id,
                        contact.FullName,
                        contact.PhonePrimary,
                        contact.PhoneSecondary,
                        contact.Email,
                        contact.Category,
                        contact.Company,
                        contact.Address,
                        contact.Notes,
                        contact.LastUpdated.ToString(
                            TimestampFormat,
                            CultureInfo.InvariantCulture)
                    ]);
                }

                writer.Flush();
            }

            // Replace the destination only after the complete
            // temporary file has been written successfully.
            if (File.Exists(fullPath))
            {
                File.Move(
                    temporaryPath,
                    fullPath,
                    overwrite: true);
            }
            else
            {
                File.Move(temporaryPath, fullPath);
            }
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                try
                {
                    File.Delete(temporaryPath);
                }
                catch
                {
                    // Ignore temporary-file cleanup errors.
                }
            }
        }
    }

    // ============================================================
    // HEADER NORMALIZATION
    // ============================================================

    private static string NormalizeHeader(string header)
    {
        return new string(
            header
                .Where(char.IsLetterOrDigit)
                .Select(char.ToLowerInvariant)
                .ToArray());
    }

    // ============================================================
    // CSV WRITER
    // ============================================================

    private static void WriteRecord(
        TextWriter writer,
        IEnumerable<string?> values)
    {
        writer.WriteLine(
            string.Join(",", values.Select(EscapeCsv)));
    }

    private static string EscapeCsv(string? value)
    {
        value ??= string.Empty;

        var mustQuote =
            value.Contains(',') ||
            value.Contains('"') ||
            value.Contains('\r') ||
            value.Contains('\n') ||
            value.StartsWith(' ') ||
            value.EndsWith(' ');

        if (!mustQuote)
            return value;

        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    // ============================================================
    // CSV PARSER
    // Supports quoted commas, escaped quotes, multiline fields,
    // Windows line endings and Unix line endings.
    // ============================================================

    private static List<List<string>> ParseRecords(TextReader reader)
    {
        var records = new List<List<string>>();
        var fields = new List<string>();
        var field = new StringBuilder();

        var insideQuotes = false;
        var quoteClosed = false;

        void CompleteField()
        {
            fields.Add(field.ToString());
            field.Clear();
            quoteClosed = false;
        }

        void CompleteRecord()
        {
            CompleteField();
            records.Add(fields);
            fields = new List<string>();
        }

        while (true)
        {
            var read = reader.Read();

            if (read < 0)
                break;

            var character = (char)read;

            if (insideQuotes)
            {
                if (character == '"')
                {
                    if (reader.Peek() == '"')
                    {
                        reader.Read();
                        field.Append('"');
                    }
                    else
                    {
                        insideQuotes = false;
                        quoteClosed = true;
                    }
                }
                else
                {
                    field.Append(character);
                }

                continue;
            }

            if (quoteClosed)
            {
                if (character == ',')
                {
                    CompleteField();
                }
                else if (character == '\r')
                {
                    if (reader.Peek() == '\n')
                        reader.Read();

                    CompleteRecord();
                }
                else if (character == '\n')
                {
                    CompleteRecord();
                }
                else if (char.IsWhiteSpace(character))
                {
                    // Allow whitespace after a closing quote.
                }
                else
                {
                    throw new InvalidDataException(
                        "The CSV contains unexpected characters after a quoted field.");
                }

                continue;
            }

            if (character == '"')
            {
                if (field.Length != 0)
                {
                    throw new InvalidDataException(
                        "The CSV contains an invalid quotation mark.");
                }

                insideQuotes = true;
            }
            else if (character == ',')
            {
                CompleteField();
            }
            else if (character == '\r')
            {
                if (reader.Peek() == '\n')
                    reader.Read();

                CompleteRecord();
            }
            else if (character == '\n')
            {
                CompleteRecord();
            }
            else
            {
                field.Append(character);
            }
        }

        if (insideQuotes)
        {
            throw new InvalidDataException(
                "The CSV contains an unclosed quoted field.");
        }

        if (quoteClosed || field.Length > 0 || fields.Count > 0)
            CompleteRecord();

        return records;
    }
}
