
using System.Globalization;
using System.IO;
using ClosedXML.Excel;
using LocalExcelContacts.Models;

namespace LocalExcelContacts.Services;

public class ExcelService
{
    public const string SheetName = "Contacts";
    private const string TimestampFormat = "yyyy-MM-dd HH:mm:ss";

    private static readonly string[] Headers =
    [
        "ID", "FullName", "PhonePrimary", "PhoneSecondary", "Email",
        "Category", "Company", "Address", "Notes", "LastUpdated"
    ];

    private static readonly HashSet<string> RecognizedHeaders =
        new(Headers, StringComparer.OrdinalIgnoreCase);

    private static readonly string AppDataFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LocalExcelContacts");

    private static readonly string SettingsFilePath =
        Path.Combine(AppDataFolder, "last_db.txt");

    public static string DefaultDatabasePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        "LocalExcelContacts", "Contacts.xlsx");

    public string LoadLastDatabasePath()
    {
        try
        {
            if (File.Exists(SettingsFilePath))
            {
                var saved = File.ReadAllText(SettingsFilePath).Trim();

                if (!string.IsNullOrWhiteSpace(saved))
                    return saved;
            }
        }
        catch
        {
            // Fall back to the default database path.
        }

        return DefaultDatabasePath;
    }

    public void SaveLastDatabasePath(string filePath)
    {
        try
        {
            Directory.CreateDirectory(AppDataFolder);
            File.WriteAllText(SettingsFilePath, filePath);
        }
        catch
        {
            // Non-critical preference write failure.
        }
    }

    public void EnsureDatabaseExists(string filePath)
    {
        if (!File.Exists(filePath))
            SaveAll(filePath, Array.Empty<Contact>());
    }

    public List<Contact> LoadContacts(string filePath)
    {
        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException(
                "Excel database file was not found.",
                filePath);
        }

        try
        {
            using var stream = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite);

            using var workbook = new XLWorkbook(stream);

            // Validate that the workbook contains at least one worksheet.
            if (!workbook.Worksheets.Any())
            {
                throw new InvalidOperationException(
                    "The selected Excel workbook does not contain any worksheets. " +
                    "Please select a valid LocalExcelContacts database.");
            }

            // Prefer the Contacts worksheet.
            // Fall back to the first worksheet for older compatible databases.
            var worksheet = workbook.TryGetWorksheet(
                SheetName,
                out var contactsSheet)
                    ? contactsSheet
                    : workbook.Worksheets.First();

            // Validate that the worksheet contains a header row.
            var headerRow = worksheet.FirstRowUsed();

            if (headerRow is null)
            {
                throw new InvalidOperationException(
                    "The selected worksheet is empty or has no header row. " +
                    "Please select a valid LocalExcelContacts database.");
            }

            // Build a case-insensitive header dictionary.
            var headerMap = new Dictionary<string, int>(
                StringComparer.OrdinalIgnoreCase);

            foreach (var cell in headerRow.CellsUsed())
            {
                var headerName = cell.GetString().Trim();

                if (!string.IsNullOrWhiteSpace(headerName) &&
                    !headerMap.ContainsKey(headerName))
                {
                    headerMap[headerName] = cell.Address.ColumnNumber;
                }
            }

            // Validate the workbook schema.
            // FullName is mandatory, along with at least two other
            // recognized columns. This allows older compatible
            // workbooks with optional columns to continue working.
            var recognizedHeaderCount = headerMap.Keys.Count(
                RecognizedHeaders.Contains);

            if (!headerMap.ContainsKey("FullName") ||
                recognizedHeaderCount < 3)
            {
                throw new InvalidOperationException(
                    "This worksheet does not appear to be a valid " +
                    "LocalExcelContacts database.\n\n" +
                    "The worksheet must contain the FullName column " +
                    "and at least two other recognized contact columns.\n\n" +
                    "No data has been changed.");
            }

            var contacts = new List<Contact>();

            var usedIds = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);

            var startRow = headerRow.RowNumber() + 1;

            var lastRow = worksheet.LastRowUsed()?.RowNumber()
                ?? startRow - 1;

            for (var rowNumber = startRow;
                 rowNumber <= lastRow;
                 rowNumber++)
            {
                var row = worksheet.Row(rowNumber);

                if (row.IsEmpty())
                    continue;

                var fullName = GetText(row, headerMap, "FullName");
                var phonePrimary = GetText(row, headerMap, "PhonePrimary");
                var phoneSecondary = GetText(row, headerMap, "PhoneSecondary");
                var email = GetText(row, headerMap, "Email");

                // Ignore completely empty contact records.
                if (string.IsNullOrWhiteSpace(fullName) &&
                    string.IsNullOrWhiteSpace(phonePrimary) &&
                    string.IsNullOrWhiteSpace(phoneSecondary) &&
                    string.IsNullOrWhiteSpace(email))
                {
                    continue;
                }

                // Generate an ID if it is missing or duplicated.
                var id = GetText(row, headerMap, "ID");

                if (string.IsNullOrWhiteSpace(id) ||
                    !usedIds.Add(id))
                {
                    id = GenerateId(usedIds);
                }

                // Read and parse the last-updated timestamp.
                var lastUpdated = DateTime.Now;

                if (headerMap.TryGetValue("LastUpdated", out var dateColumn))
                {
                    var dateCell = row.Cell(dateColumn);

                    if (dateCell.TryGetValue<DateTime>(out var dateTime))
                    {
                        lastUpdated = dateTime;
                    }
                    else if (DateTime.TryParseExact(
                        dateCell.GetString().Trim(),
                        TimestampFormat,
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeLocal,
                        out var exactDate))
                    {
                        lastUpdated = exactDate;
                    }
                    else if (DateTime.TryParse(
                        dateCell.GetString().Trim(),
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeLocal,
                        out var parsedDate))
                    {
                        lastUpdated = parsedDate;
                    }
                }

                contacts.Add(new Contact
                {
                    Id = id,
                    FullName = fullName,
                    PhonePrimary = phonePrimary,
                    PhoneSecondary = phoneSecondary,
                    Email = email,
                    Category = GetText(row, headerMap, "Category"),
                    Company = GetText(row, headerMap, "Company"),
                    Address = GetText(row, headerMap, "Address"),
                    Notes = GetText(row, headerMap, "Notes"),
                    LastUpdated = lastUpdated
                });
            }

            return contacts
                .OrderBy(
                    c => c.FullName,
                    StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (IOException ex)
        {
            throw new IOException(
                "Unable to read the Excel file right now. " +
                "Check that it is not exclusively locked by another program.",
                ex);
        }
        catch (Exception ex) when (
            ex is InvalidDataException or ArgumentException)
        {
            throw new InvalidOperationException(
                "The selected file is not a valid .xlsx Excel workbook.",
                ex);
        }
    }

    public string SaveAll(
        string filePath,
        IEnumerable<Contact> contacts)
    {
        var fullPath = Path.GetFullPath(filePath);

        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new ArgumentException(
                "Invalid database file path.",
                nameof(filePath));

        Directory.CreateDirectory(directory);

        var fileNameWithoutExt =
            Path.GetFileNameWithoutExtension(fullPath);

        var tempPath = Path.Combine(
            directory,
            $".{fileNameWithoutExt}.{Guid.NewGuid():N}.tmp.xlsx");

        var backupPath = Path.Combine(
            directory,
            $"{fileNameWithoutExt}.bak.xlsx");

        var orderedContacts = contacts
            .OrderBy(
                c => c.FullName,
                StringComparer.OrdinalIgnoreCase)
            .ToList();

        try
        {
            using (var workbook = new XLWorkbook())
            {
                var worksheet = workbook.Worksheets.Add(SheetName);

                // Write column headers.
                for (var column = 0; column < Headers.Length; column++)
                {
                    worksheet.Cell(1, column + 1).Value =
                        Headers[column];
                }

                // Style the header row.
                var headerRange = worksheet.Range(
                    1, 1, 1, Headers.Length);

                headerRange.Style.Font.Bold = true;
                headerRange.Style.Font.FontColor = XLColor.White;

                headerRange.Style.Fill.BackgroundColor =
                    XLColor.FromHtml("#1E293B");

                headerRange.Style.Alignment.Vertical =
                    XLAlignmentVerticalValues.Center;

                worksheet.Row(1).Height = 26;

                // Preserve IDs, phone numbers and timestamps as text.
                worksheet.Column(1).Style.NumberFormat.Format = "@";
                worksheet.Column(3).Style.NumberFormat.Format = "@";
                worksheet.Column(4).Style.NumberFormat.Format = "@";
                worksheet.Column(10).Style.NumberFormat.Format = "@";

                var rowNumber = 2;

                foreach (var contact in orderedContacts)
                {
                    worksheet.Cell(rowNumber, 1).Value = contact.Id;
                    worksheet.Cell(rowNumber, 2).Value = contact.FullName;
                    worksheet.Cell(rowNumber, 3).Value = contact.PhonePrimary;
                    worksheet.Cell(rowNumber, 4).Value = contact.PhoneSecondary;
                    worksheet.Cell(rowNumber, 5).Value = contact.Email;
                    worksheet.Cell(rowNumber, 6).Value = contact.Category;
                    worksheet.Cell(rowNumber, 7).Value = contact.Company;
                    worksheet.Cell(rowNumber, 8).Value = contact.Address;
                    worksheet.Cell(rowNumber, 9).Value = contact.Notes;

                    worksheet.Cell(rowNumber, 10).Value =
                        contact.LastUpdated.ToString(
                            TimestampFormat,
                            CultureInfo.InvariantCulture);

                    rowNumber++;
                }

                // Configure worksheet usability.
                var lastRow = Math.Max(1, rowNumber - 1);

                worksheet.Range(
                    1, 1, lastRow, Headers.Length).SetAutoFilter();

                worksheet.SheetView.FreezeRows(1);

                worksheet.Column(8).Style.Alignment.WrapText = true;
                worksheet.Column(9).Style.Alignment.WrapText = true;

                // Adjust column widths.
                for (var columnNumber = 1;
                     columnNumber <= Headers.Length;
                     columnNumber++)
                {
                    var column = worksheet.Column(columnNumber);

                    column.AdjustToContents();

                    if (column.Width < 12)
                        column.Width = 12;

                    if (column.Width > 48)
                        column.Width = 48;
                }

                workbook.SaveAs(tempPath);
            }

            // Replace the existing database atomically,
            // retaining a backup of the previous version.
            if (File.Exists(fullPath))
            {
                File.Replace(
                    tempPath,
                    fullPath,
                    backupPath,
                    ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(tempPath, fullPath);
            }

            return backupPath;
        }
        catch (IOException ex)
        {
            throw new IOException(
                "Could not save changes because the Excel file " +
                "(or its backup copy) is currently open in Microsoft Excel " +
                "or another app. Close Excel and try again.",
                ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new IOException(
                "Permission denied while writing to the database folder. " +
                "Check if the file is marked Read-Only.",
                ex);
        }
        finally
        {
            // Clean up temporary files.
            if (File.Exists(tempPath))
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch
                {
                    // Ignore cleanup errors on orphaned temporary files.
                }
            }
        }
    }

    public static string GenerateId(HashSet<string> existingIds)
    {
        string candidate;

        do
        {
            candidate =
                $"C-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
        }
        while (!existingIds.Add(candidate));

        return candidate;
    }

    private static string GetText(
        IXLRow row,
        Dictionary<string, int> headerMap,
        string headerName)
    {
        if (!headerMap.TryGetValue(headerName, out var column))
            return string.Empty;

        return row.Cell(column).GetString().Trim();
    }
}
