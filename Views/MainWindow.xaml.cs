
using LocalExcelContacts.Helpers;
using LocalExcelContacts.Models;
using LocalExcelContacts.Services;
using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Mail;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace LocalExcelContacts.Views;

public partial class MainWindow : Window
{
    private const string AllCategoriesLabel = "All Categories";
    private const double SimilarNameThreshold = 0.88;
    private const int MaximumDisplayedMatches = 5;

    private readonly ExcelService _excelService = new();
    private readonly CsvService _csvService = new();
    private readonly ObservableCollection<Contact> _filteredContacts = new();

    private List<Contact> _allContacts = new();

    private string _currentDbPath = ExcelService.DefaultDatabasePath;
    private bool _isUpdatingFilters;

    private sealed record DuplicateContactMatch(
        Contact ExistingContact,
        IReadOnlyList<string> Reasons);

    public MainWindow()
    {
        InitializeComponent();

        ContactsListView.ItemsSource = _filteredContacts;

        Loaded += MainWindow_Loaded;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _currentDbPath = _excelService.LoadLastDatabasePath();

        try
        {
            _excelService.EnsureDatabaseExists(_currentDbPath);
            LoadDatabase(_currentDbPath);
        }
        catch (Exception ex)
        {
            SetStatus($"Could not open default database: {ex.Message}", true);

            MessageBox.Show(
                this,
                ex.Message,
                "Database Error",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);

            UpdateDbPathLabels();
        }
    }

    private void LoadDatabase(string path, string? preserveSelectedId = null)
    {
        var loaded = _excelService.LoadContacts(path);

        _allContacts = loaded;
        _currentDbPath = Path.GetFullPath(path);

        _excelService.SaveLastDatabasePath(_currentDbPath);

        UpdateDbPathLabels();
        RefreshCategoryOptions();
        ApplyFilters(preserveSelectedId);

        SetStatus(
            $"Loaded {_allContacts.Count} contact(s) from {Path.GetFileName(_currentDbPath)}.");
    }

    private void UpdateDbPathLabels()
    {
        DbFileNameText.Text = Path.GetFileName(_currentDbPath);
        DbPathText.Text = _currentDbPath;
    }

    private void RefreshCategoryOptions()
    {
        _isUpdatingFilters = true;

        try
        {
            var previous =
                CategoryFilterCombo.SelectedItem as string ?? AllCategoriesLabel;

            var options = new List<string>
            {
                AllCategoriesLabel
            };

            options.AddRange(
                _allContacts
                    .Select(c => c.Category)
                    .Where(c => !string.IsNullOrWhiteSpace(c))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(c => c, StringComparer.OrdinalIgnoreCase));

            CategoryFilterCombo.ItemsSource = options;

            CategoryFilterCombo.SelectedItem =
                options.Contains(previous, StringComparer.OrdinalIgnoreCase)
                    ? options.First(o => string.Equals(
                        o,
                        previous,
                        StringComparison.OrdinalIgnoreCase))
                    : AllCategoriesLabel;
        }
        finally
        {
            _isUpdatingFilters = false;
        }
    }

    private void ApplyFilters(string? selectId = null)
    {
        var query = SearchBox.Text.Trim();
        var queryDigits = PhoneHelper.DigitsOnly(query);

        var selectedCategory =
            CategoryFilterCombo.SelectedItem as string ?? AllCategoriesLabel;

        var filtered = _allContacts.Where(c =>
        {
            if (!string.Equals(
                selectedCategory,
                AllCategoriesLabel,
                StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(
                    c.Category,
                    selectedCategory,
                    StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (string.IsNullOrEmpty(query))
                return true;

            var textMatch =
                c.FullName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                c.PhonePrimary.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                c.PhoneSecondary.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                c.Email.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                c.Company.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                c.Category.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                c.Address.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                c.Notes.Contains(query, StringComparison.OrdinalIgnoreCase);

            if (textMatch)
                return true;

            if (queryDigits.Length >= 3)
            {
                return PhoneHelper.DigitsOnly(c.PhonePrimary).Contains(queryDigits) ||
                       PhoneHelper.DigitsOnly(c.PhoneSecondary).Contains(queryDigits);
            }

            return false;
        }).ToList();

        _filteredContacts.Clear();

        foreach (var contact in filtered)
            _filteredContacts.Add(contact);

        CountText.Text = _filteredContacts.Count == _allContacts.Count
            ? $"{_allContacts.Count} {(_allContacts.Count == 1 ? "contact" : "contacts")}"
            : $"{_filteredContacts.Count} of {_allContacts.Count}";

        var targetId =
            selectId ?? (ContactsListView.SelectedItem as Contact)?.Id;

        if (!string.IsNullOrEmpty(targetId))
        {
            ContactsListView.SelectedItem =
                _filteredContacts.FirstOrDefault(c => c.Id == targetId);
        }
        else
        {
            ContactsListView.SelectedItem = _filteredContacts.FirstOrDefault();
        }

        UpdateDetailPanel(ContactsListView.SelectedItem as Contact);
    }

    private void UpdateDetailPanel(Contact? contact)
    {
        if (contact is null)
        {
            EmptyStatePanel.Visibility = Visibility.Visible;
            DetailPanel.Visibility = Visibility.Collapsed;
            return;
        }

        EmptyStatePanel.Visibility = Visibility.Collapsed;
        DetailPanel.Visibility = Visibility.Visible;

        AvatarText.Text = contact.Initials;
        DetailNameText.Text = contact.FullName;

        SetSectionVisibility(
            DetailCategoryBadge,
            DetailCategoryText,
            contact.Category);

        DetailCompanyText.Text = contact.Company;

        DetailCompanyText.Visibility =
            string.IsNullOrWhiteSpace(contact.Company)
                ? Visibility.Collapsed
                : Visibility.Visible;

        SetSectionVisibility(
            DetailPhonePrimaryPanel,
            DetailPhonePrimaryText,
            contact.PhonePrimary);

        SetSectionVisibility(
            DetailPhoneSecondaryPanel,
            DetailPhoneSecondaryText,
            contact.PhoneSecondary);

        SetSectionVisibility(
            DetailEmailPanel,
            DetailEmailText,
            contact.Email);

        SetSectionVisibility(
            DetailAddressPanel,
            DetailAddressText,
            contact.Address);

        SetSectionVisibility(
            DetailNotesPanel,
            DetailNotesText,
            contact.Notes);

        DetailUpdatedText.Text =
            $"Last updated: {contact.LastUpdatedDisplay}";

        DetailIdText.Text = $"ID: {contact.Id}";
    }

    private static void SetSectionVisibility(
        FrameworkElement container,
        TextBlock textBlock,
        string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            container.Visibility = Visibility.Collapsed;
        }
        else
        {
            textBlock.Text = value;
            container.Visibility = Visibility.Visible;
        }
    }

    private IEnumerable<string> GetExistingCategories()
    {
        return _allContacts
            .Select(c => c.Category)
            .Where(c => !string.IsNullOrWhiteSpace(c));
    }

    // ============================================================
    // DUPLICATE CONTACT DETECTION
    // ============================================================

    private IReadOnlyList<DuplicateContactMatch> FindPotentialDuplicates(
        Contact candidate,
        string? excludeContactId = null)
    {
        return FindPotentialDuplicates(candidate, _allContacts, excludeContactId);
    }

    private IReadOnlyList<DuplicateContactMatch> FindPotentialDuplicates(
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
        var digits = PhoneHelper.DigitsOnly(rawPhone);

        if (string.IsNullOrWhiteSpace(digits))
            return;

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

        if (digits.Length >= 7)
            numbers.Add(digits);
    }

    private static string NormalizeEmail(string? email)
    {
        return (email ?? string.Empty).Trim();
    }

    private static string NormalizeName(string? name)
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

    private static double CalculateNameSimilarity(
        string left,
        string right)
    {
        var maximumLength = Math.Max(left.Length, right.Length);

        if (maximumLength == 0)
            return 1.0;

        var distance = CalculateLevenshteinDistance(left, right);

        return 1.0 - (double)distance / maximumLength;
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

    private bool ConfirmDuplicateSave(
        Contact candidate,
        IReadOnlyList<DuplicateContactMatch> matches)
    {
        if (matches.Count == 0)
            return true;

        var message = new StringBuilder();

        message.AppendLine(
            "We found existing contacts that may be duplicates.");

        message.AppendLine();
        message.AppendLine($"New contact: {candidate.FullName}");
        message.AppendLine();

        foreach (var match in matches.Take(MaximumDisplayedMatches))
        {
            var existing = match.ExistingContact;

            message.AppendLine($"• {existing.FullName}");
            message.AppendLine($"  ID: {existing.Id}");

            message.AppendLine(
                $"  Match: {string.Join(", ", match.Reasons)}");

            if (!string.IsNullOrWhiteSpace(existing.PhonePrimary))
            {
                message.AppendLine(
                    $"  Primary phone: {existing.PhonePrimary}");
            }

            if (!string.IsNullOrWhiteSpace(existing.PhoneSecondary))
            {
                message.AppendLine(
                    $"  Secondary phone: {existing.PhoneSecondary}");
            }

            if (!string.IsNullOrWhiteSpace(existing.Email))
            {
                message.AppendLine(
                    $"  Email: {existing.Email}");
            }

            message.AppendLine();
        }

        if (matches.Count > MaximumDisplayedMatches)
        {
            message.AppendLine(
                $"And {matches.Count - MaximumDisplayedMatches} more possible match(es).");

            message.AppendLine();
        }

        message.AppendLine("No contacts have been changed yet.");
        message.AppendLine();
        message.AppendLine("Do you want to save this contact anyway?");

        var result = MessageBox.Show(
            this,
            message.ToString(),
            "Possible Duplicate Contacts",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);

        return result == MessageBoxResult.Yes;
    }

    // ============================================================
    // SAVE CONTACTS
    // ============================================================

    private void SaveWorkingCopy(
        List<Contact> updatedList,
        string? selectId,
        string successMessage)
    {
        try
        {
            var backupPath = _excelService.SaveAll(
                _currentDbPath,
                updatedList);

            _allContacts = updatedList
                .OrderBy(
                    c => c.FullName,
                    StringComparer.OrdinalIgnoreCase)
                .ToList();

            RefreshCategoryOptions();
            ApplyFilters(selectId);

            SetStatus(
                $"{successMessage} Backup: {Path.GetFileName(backupPath)}");
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, true);

            MessageBox.Show(
                this,
                ex.Message,
                "Save Failed",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void BtnAdd_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ContactDialog(GetExistingCategories())
        {
            Owner = this
        };

        if (dialog.ShowDialog() != true ||
            dialog.ResultContact is null)
        {
            return;
        }

        var newContact = dialog.ResultContact;

        var duplicates = FindPotentialDuplicates(newContact);

        if (!ConfirmDuplicateSave(newContact, duplicates))
        {
            SetStatus("Adding contact cancelled.");
            return;
        }

        var workingCopy = _allContacts
            .Select(c => c.Clone())
            .ToList();

        var usedIds = new HashSet<string>(
            workingCopy.Select(c => c.Id),
            StringComparer.OrdinalIgnoreCase);

        newContact.Id = ExcelService.GenerateId(usedIds);
        newContact.LastUpdated = DateTime.Now;

        workingCopy.Add(newContact);

        SaveWorkingCopy(
            workingCopy,
            newContact.Id,
            $"Added {newContact.FullName}.");
    }

    private void BtnEdit_Click(object sender, RoutedEventArgs e)
    {
        EditSelectedContact();
    }

    private void ContactsListView_MouseDoubleClick(
        object sender,
        MouseButtonEventArgs e)
    {
        if (ContactsListView.SelectedItem is Contact)
            EditSelectedContact();
    }

    private void EditSelectedContact()
    {
        if (ContactsListView.SelectedItem is not Contact selected)
            return;

        var dialog = new ContactDialog(
            GetExistingCategories(),
            selected)
        {
            Owner = this
        };

        if (dialog.ShowDialog() != true ||
            dialog.ResultContact is null)
        {
            return;
        }

        var updatedContact = dialog.ResultContact;

        var duplicates = FindPotentialDuplicates(
            updatedContact,
            selected.Id);

        if (!ConfirmDuplicateSave(updatedContact, duplicates))
        {
            SetStatus("Contact update cancelled.");
            return;
        }

        var workingCopy = _allContacts
            .Select(c => c.Clone())
            .ToList();

        var index = workingCopy.FindIndex(
            c => c.Id == selected.Id);

        if (index < 0)
            return;

        workingCopy[index] = updatedContact;

        SaveWorkingCopy(
            workingCopy,
            updatedContact.Id,
            $"Updated {updatedContact.FullName}.");
    }

    private void BtnDelete_Click(object sender, RoutedEventArgs e)
    {
        if (ContactsListView.SelectedItem is not Contact selected)
            return;

        var confirm = MessageBox.Show(
            this,
            $"Delete \"{selected.FullName}\" from {Path.GetFileName(_currentDbPath)}?",
            "Confirm Delete",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes)
            return;

        var workingCopy = _allContacts
            .Where(c => c.Id != selected.Id)
            .Select(c => c.Clone())
            .ToList();

        SaveWorkingCopy(
            workingCopy,
            null,
            $"Deleted {selected.FullName}.");
    }

    // ============================================================
    // DATABASE OPERATIONS
    // ============================================================

    private void BtnOpenDb_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Open Excel Contacts Database",
            Filter = "Excel Workbook (*.xlsx)|*.xlsx",
            InitialDirectory = Path.GetDirectoryName(_currentDbPath)
        };

        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            LoadDatabase(dialog.FileName);
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, true);

            MessageBox.Show(
                this,
                ex.Message,
                "Open Failed",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void BtnNewDb_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Create New Excel Contacts Database",
            Filter = "Excel Workbook (*.xlsx)|*.xlsx",
            FileName = "Contacts.xlsx",
            InitialDirectory = Path.GetDirectoryName(_currentDbPath)
        };

        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            _excelService.SaveAll(
                dialog.FileName,
                Array.Empty<Contact>());

            LoadDatabase(dialog.FileName);

            SetStatus(
                $"Created new database: {Path.GetFileName(dialog.FileName)}.");
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, true);

            MessageBox.Show(
                this,
                ex.Message,
                "Create Failed",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void BtnRefresh_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var selectedId =
                (ContactsListView.SelectedItem as Contact)?.Id;

            LoadDatabase(_currentDbPath, selectedId);
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, true);

            MessageBox.Show(
                this,
                ex.Message,
                "Refresh Failed",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    // ============================================================
    // CSV IMPORT AND EXPORT
    // ============================================================

    private void BtnExportCsv_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export All Contacts to CSV",
            Filter = "CSV File (*.csv)|*.csv",
            DefaultExt = ".csv",
            AddExtension = true,
            FileName = Path.GetFileNameWithoutExtension(_currentDbPath) + ".csv"
        };

        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            _csvService.ExportContacts(dialog.FileName, _allContacts);

            SetStatus(
                $"Exported {_allContacts.Count} contact(s) to {Path.GetFileName(dialog.FileName)}.");

            MessageBox.Show(
                this,
                $"{_allContacts.Count} contact(s) exported successfully.\n\n{dialog.FileName}",
                "CSV Export Complete",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            SetStatus($"CSV export failed: {ex.Message}", true);

            MessageBox.Show(
                this,
                ex.Message,
                "CSV Export Failed",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void BtnImportCsv_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import Contacts from CSV",
            Filter = "CSV File (*.csv)|*.csv",
            Multiselect = false
        };

        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            // Read and parse the CSV without modifying the current database.
            var importResult = _csvService.ReadContacts(dialog.FileName);

            if (importResult.Contacts.Count == 0)
            {
                MessageBox.Show(
                    this,
                    "No valid contacts were found in the selected CSV file.",
                    "CSV Import",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                return;
            }

            // Assign unique IDs before import.
            var usedIds = new HashSet<string>(
                _allContacts.Select(c => c.Id),
                StringComparer.OrdinalIgnoreCase);

            foreach (var contact in importResult.Contacts)
            {
                var importedId = contact.Id.Trim();

                if (string.IsNullOrWhiteSpace(importedId) ||
                    !usedIds.Add(importedId))
                {
                    contact.Id = ExcelService.GenerateId(usedIds);
                }
                else
                {
                    contact.Id = importedId;
                }
            }

            // Check against the existing database and earlier CSV rows.
            var comparisonContacts = _allContacts.ToList();

            var duplicateDetails =
                new Dictionary<Contact, IReadOnlyList<DuplicateContactMatch>>();

            foreach (var contact in importResult.Contacts)
            {
                var matches = FindPotentialDuplicates(
                    contact,
                    comparisonContacts);

                if (matches.Count > 0)
                {
                    duplicateDetails[contact] = matches;
                }
                else
                {
                    comparisonContacts.Add(contact);
                }
            }

            // Prepare the import preview.
            var preview = new StringBuilder();

            preview.AppendLine("CSV IMPORT PREVIEW");
            preview.AppendLine("--------------------------------");
            preview.AppendLine($"File: {Path.GetFileName(dialog.FileName)}");
            preview.AppendLine();

            preview.AppendLine($"CSV data rows: {importResult.DataRows}");
            preview.AppendLine($"Valid contacts: {importResult.Contacts.Count}");
            preview.AppendLine($"Blank rows skipped: {importResult.SkippedBlankRows}");
            preview.AppendLine($"Invalid rows skipped: {importResult.SkippedInvalidRows}");
            preview.AppendLine($"Possible duplicates: {duplicateDetails.Count}");

            preview.AppendLine();
            preview.AppendLine("Automatically mapped columns:");

            preview.AppendLine(
                importResult.MappedColumns.Count == 0
                    ? "None"
                    : string.Join(", ", importResult.MappedColumns));

            if (importResult.UnrecognizedHeaders.Count > 0)
            {
                preview.AppendLine();
                preview.AppendLine("Unrecognized columns (will be ignored):");

                preview.AppendLine(
                    string.Join(", ", importResult.UnrecognizedHeaders));
            }

            preview.AppendLine();
            preview.AppendLine("CONTACT PREVIEW");
            preview.AppendLine("--------------------------------");

            foreach (var contact in importResult.Contacts.Take(5))
            {
                preview.AppendLine($"Name: {contact.FullName}");

                if (!string.IsNullOrWhiteSpace(contact.PhonePrimary))
                    preview.AppendLine($"Phone: {contact.PhonePrimary}");

                if (!string.IsNullOrWhiteSpace(contact.Email))
                    preview.AppendLine($"Email: {contact.Email}");

                preview.AppendLine();
            }

            if (importResult.Contacts.Count > 5)
            {
                preview.AppendLine(
                    $"...and {importResult.Contacts.Count - 5} more contact(s).");
            }

            if (duplicateDetails.Count > 0)
            {
                preview.AppendLine();
                preview.AppendLine("POSSIBLE DUPLICATES");
                preview.AppendLine("--------------------------------");

                foreach (var item in duplicateDetails.Take(5))
                {
                    preview.AppendLine(
                        $"{item.Key.FullName} may match:");

                    foreach (var match in item.Value.Take(3))
                    {
                        preview.AppendLine(
                            $"  • {match.ExistingContact.FullName} " +
                            $"({string.Join(", ", match.Reasons)})");
                    }

                    preview.AppendLine();
                }

                if (duplicateDetails.Count > 5)
                {
                    preview.AppendLine(
                        $"...and {duplicateDetails.Count - 5} more contact(s) with possible matches.");
                }

                preview.AppendLine();
                preview.AppendLine("Choose an import action:");
                preview.AppendLine("YES = Import contacts without detected duplicates.");
                preview.AppendLine("NO = Import all valid contacts, including possible duplicates.");
                preview.AppendLine("CANCEL = Cancel the import.");
            }
            else
            {
                preview.AppendLine();
                preview.AppendLine("No possible duplicates were detected.");
                preview.AppendLine();
                preview.AppendLine("YES = Import all valid contacts.");
                preview.AppendLine("NO or CANCEL = Cancel the import.");
            }

            var confirmation = MessageBox.Show(
                this,
                preview.ToString(),
                "CSV Import Preview",
                MessageBoxButton.YesNoCancel,
                duplicateDetails.Count > 0
                    ? MessageBoxImage.Warning
                    : MessageBoxImage.Information,
                MessageBoxResult.Cancel);

            if (confirmation == MessageBoxResult.Cancel ||
                confirmation == MessageBoxResult.None)
            {
                SetStatus("CSV import cancelled.");
                return;
            }

            if (duplicateDetails.Count == 0 &&
                confirmation != MessageBoxResult.Yes)
            {
                SetStatus("CSV import cancelled.");
                return;
            }

            // YES: Skip possible duplicates.
            // NO: Import all valid contacts.
            var contactsToImport = confirmation == MessageBoxResult.Yes
                ? importResult.Contacts
                    .Where(c => !duplicateDetails.ContainsKey(c))
                    .ToList()
                : importResult.Contacts;

            var skippedDuplicates =
                importResult.Contacts.Count - contactsToImport.Count;

            if (contactsToImport.Count == 0)
            {
                MessageBox.Show(
                    this,
                    "All valid contacts were identified as possible duplicates. " +
                    "Nothing was imported.",
                    "CSV Import",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                SetStatus("No contacts imported.");
                return;
            }

            // Only save after the user confirms the preview.
            var workingCopy = _allContacts
                .Select(c => c.Clone())
                .ToList();

            workingCopy.AddRange(
                contactsToImport.Select(c => c.Clone()));

            SaveWorkingCopy(
                workingCopy,
                null,
                $"Imported {contactsToImport.Count} contact(s). " +
                $"Skipped {skippedDuplicates} possible duplicate(s), " +
                $"{importResult.SkippedInvalidRows} invalid row(s), " +
                $"and {importResult.SkippedBlankRows} blank row(s).");
        }
        catch (Exception ex)
        {
            SetStatus($"CSV import failed: {ex.Message}", true);

            MessageBox.Show(
                this,
                ex.Message,
                "CSV Import Failed",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    // ============================================================
    // CONTACT ACTIONS
    // ============================================================

    private void BtnCopyPhone1_Click(object sender, RoutedEventArgs e)
    {
        if (ContactsListView.SelectedItem is Contact c)
            CopyToClipboard(c.PhonePrimary, "Primary phone");
    }

    private void BtnCopyPhone2_Click(object sender, RoutedEventArgs e)
    {
        if (ContactsListView.SelectedItem is Contact c)
            CopyToClipboard(c.PhoneSecondary, "Secondary phone");
    }

    private void BtnCopyEmail_Click(object sender, RoutedEventArgs e)
    {
        if (ContactsListView.SelectedItem is Contact c)
            CopyToClipboard(c.Email, "Email address");
    }

    private void BtnWhatsApp_Click(object sender, RoutedEventArgs e)
    {
        if (ContactsListView.SelectedItem is not Contact c)
            return;

        var url = PhoneHelper.GetWhatsAppUrl(c.PhonePrimary);

        if (url is null)
        {
            SetStatus(
                "Phone number is too short to open WhatsApp.",
                true);

            return;
        }

        OpenExternal(url);
    }

    private void BtnMailTo_Click(object sender, RoutedEventArgs e)
    {
        if (ContactsListView.SelectedItem is not Contact c)
            return;

        if (!MailAddress.TryCreate(c.Email.Trim(), out var parsed))
        {
            SetStatus(
                "Email address format looks invalid.",
                true);

            return;
        }

        OpenExternal($"mailto:{parsed.Address}");
    }

    private void BtnOpenFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (File.Exists(_currentDbPath))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/select,\"{_currentDbPath}\"",
                    UseShellExecute = true
                });
            }
            else
            {
                var directory = Path.GetDirectoryName(_currentDbPath);

                if (!string.IsNullOrEmpty(directory) &&
                    Directory.Exists(directory))
                {
                    OpenExternal(directory);
                }
            }
        }
        catch (Exception ex)
        {
            SetStatus($"Could not open folder: {ex.Message}", true);
        }
    }

    // ============================================================
    // SEARCH AND FILTER EVENTS
    // ============================================================

    private void SearchBox_TextChanged(
        object sender,
        TextChangedEventArgs e)
    {
        if (IsLoaded)
            ApplyFilters();
    }

    private void BtnClearSearch_Click(
        object sender,
        RoutedEventArgs e)
    {
        SearchBox.Clear();
        SearchBox.Focus();
    }

    private void CategoryFilterCombo_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (IsLoaded && !_isUpdatingFilters)
            ApplyFilters();
    }

    private void ContactsListView_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        UpdateDetailPanel(ContactsListView.SelectedItem as Contact);
    }

    // ============================================================
    // COMMON HELPERS
    // ============================================================

    private void CopyToClipboard(string value, string label)
    {
        if (string.IsNullOrWhiteSpace(value))
            return;

        try
        {
            Clipboard.SetText(value);
            SetStatus($"Copied {label}: {value}");
        }
        catch (Exception ex)
        {
            SetStatus($"Clipboard unavailable: {ex.Message}", true);
        }
    }

    private void OpenExternal(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = target,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            SetStatus($"Could not launch target: {ex.Message}", true);
        }
    }

    private void SetStatus(string message, bool isError = false)
    {
        StatusText.Text = message;

        StatusDot.Fill = isError
            ? new SolidColorBrush(Color.FromRgb(220, 38, 38))
            : new SolidColorBrush(Color.FromRgb(22, 163, 74));
    }
}
