
using Kith.Helpers;
using Kith.Models;
using Kith.Services;
using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Mail;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Kith.Views;

public partial class MainWindow : Window
{
    private const string AllCategoriesLabel = "All Categories";
    private const int MaximumDisplayedMatches = 5;

    private readonly SettingsService _settingsService = new();
    private readonly ExcelService _excelService = new();
    private readonly CsvService _csvService = new();
    private readonly DuplicateService _duplicateService = new();
    private readonly ContactFilterService _contactFilterService = new();
    private readonly ContactStoreService _contactStoreService;
    private readonly WorkbookWatcherService _workbookWatcherService = new();
    private readonly GlobalHotkeyService _globalHotkeyService = new();
    private readonly ObservableCollection<Contact> _filteredContacts = new();

    private TrayIconService _trayIconService = null!;
    private QuickSearchWindow? _quickSearchWindow;
    private List<Contact> _allContacts = new();

    private string _currentDbPath = string.Empty;
    private bool _isUpdatingFilters;
    private bool _isLoadingSettings = true;
    private bool _hasPendingExternalChange;
    private bool _trayBalloonShown;
    private bool _isExiting;

    public MainWindow()
    {
        _contactStoreService = new ContactStoreService(_duplicateService);
        _currentDbPath = _settingsService.DefaultDatabasePath;
        InitializeComponent();

        ((App)Application.Current).ThemeService.ApplyWindowTitleBar(this);
        ThemeComboBox.SelectedValue = _settingsService.Theme.ToString();

        ContactsListView.ItemsSource = _filteredContacts;

        _trayIconService = new TrayIconService();
        _trayIconService.SetCurrentTheme(_settingsService.Theme);
        _trayIconService.ThemeSelected += TrayIconService_ThemeSelected;
        ((App)Application.Current).ThemeService.ThemeChanged += ThemeService_ThemeChanged;
        _trayIconService.OpenRequested += TrayIconService_OpenRequested;
        _trayIconService.QuickSearchRequested += TrayIconService_QuickSearchRequested;
        _trayIconService.AddContactRequested += TrayIconService_AddContactRequested;
        _trayIconService.ExitRequested += TrayIconService_ExitRequested;

        _workbookWatcherService.ExternalChangeDetected += WorkbookWatcherService_ExternalChangeDetected;
        _globalHotkeyService.HotkeyPressed += GlobalHotkeyService_HotkeyPressed;

        CloseToTrayCheckBox.IsChecked = _settingsService.MinimizeToTrayOnClose;
        _isLoadingSettings = false;

        Loaded += MainWindow_Loaded;
        SourceInitialized += MainWindow_SourceInitialized;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _currentDbPath = _settingsService.LoadLastDatabasePath();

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

        _settingsService.SaveLastDatabasePath(_currentDbPath);
        _workbookWatcherService.Watch(_currentDbPath);
        _hasPendingExternalChange = false;
        ExternalChangeBanner.Visibility = Visibility.Collapsed;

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

            var options = _contactFilterService.BuildCategoryOptions(
                _allContacts,
                AllCategoriesLabel);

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
        var selectedCategory =
            CategoryFilterCombo.SelectedItem as string ?? AllCategoriesLabel;

        var filtered = _contactFilterService.FilterContacts(
            _allContacts,
            SearchBox.Text,
            selectedCategory,
            AllCategoriesLabel);

        _filteredContacts.Clear();

        foreach (var contact in filtered)
            _filteredContacts.Add(contact);

        CountText.Text = _contactFilterService.BuildCountSummary(
            _filteredContacts.Count,
            _allContacts.Count);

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
        return _contactFilterService.GetExistingCategories(_allContacts);
    }

    // DUPLICATE CONTACT DETECTION is handled by DuplicateService.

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
            string backupPath;

            using (_workbookWatcherService.SuppressInternalWrites())
            {
                backupPath = _excelService.SaveAll(
                    _currentDbPath,
                    updatedList);
            }

            _allContacts = _contactFilterService.SortContacts(updatedList).ToList();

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
        if (!ConfirmPendingExternalChange())
            return;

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

        var duplicates = _duplicateService.FindPotentialDuplicates(newContact, _allContacts);

        if (!ConfirmDuplicateSave(newContact, duplicates))
        {
            SetStatus("Adding contact cancelled.");
            return;
        }

        var mutation = _contactStoreService.PrepareAdd(_allContacts, newContact);

        SaveWorkingCopy(
            mutation.Contacts.ToList(),
            mutation.SelectedContactId,
            mutation.SuccessMessage);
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

        if (!ConfirmPendingExternalChange())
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

        var duplicates = _duplicateService.FindPotentialDuplicates(
            updatedContact,
            _allContacts,
            selected.Id);

        if (!ConfirmDuplicateSave(updatedContact, duplicates))
        {
            SetStatus("Contact update cancelled.");
            return;
        }

        var mutation = _contactStoreService.PrepareUpdate(
            _allContacts,
            selected.Id,
            updatedContact);

        if (mutation is null)
            return;

        SaveWorkingCopy(
            mutation.Contacts.ToList(),
            mutation.SelectedContactId,
            mutation.SuccessMessage);
    }

    private void BtnDelete_Click(object sender, RoutedEventArgs e)
    {
        if (ContactsListView.SelectedItem is not Contact selected)
            return;

        if (!ConfirmPendingExternalChange())
            return;

        var confirm = MessageBox.Show(
            this,
            $"Delete \"{selected.FullName}\" from {Path.GetFileName(_currentDbPath)}?",
            "Confirm Delete",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes)
            return;

        var mutation = _contactStoreService.PrepareDelete(
            _allContacts,
            selected.Id,
            selected.FullName);

        SaveWorkingCopy(
            mutation.Contacts.ToList(),
            mutation.SelectedContactId,
            mutation.SuccessMessage);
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
            using (_workbookWatcherService.SuppressInternalWrites())
            {
                _excelService.SaveAll(
                    dialog.FileName,
                    Array.Empty<Contact>());
            }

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
        if (!ConfirmPendingExternalChange())
            return;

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
            var importPlan = _contactStoreService.PrepareCsvImport(
                _allContacts,
                importResult);

            if (importPlan.ValidContacts.Count == 0)
            {
                MessageBox.Show(
                    this,
                    "No valid contacts were found in the selected CSV file.",
                    "CSV Import",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                return;
            }

            // Prepare the import preview. Merge planning and duplicate policy
            // decisions are handled by ContactStoreService.
            var preview = new StringBuilder();

            preview.AppendLine("CSV IMPORT PREVIEW");
            preview.AppendLine("--------------------------------");
            preview.AppendLine($"File: {Path.GetFileName(dialog.FileName)}");
            preview.AppendLine();

            preview.AppendLine($"CSV data rows: {importResult.DataRows}");
            preview.AppendLine($"Valid contacts: {importPlan.ValidContacts.Count}");
            preview.AppendLine($"Blank rows skipped: {importPlan.SkippedBlankRows}");
            preview.AppendLine($"Invalid rows skipped: {importPlan.SkippedInvalidRows}");
            preview.AppendLine($"Possible duplicates: {importPlan.PossibleDuplicates.Count}");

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

            foreach (var contact in importPlan.ValidContacts.Take(5))
            {
                preview.AppendLine($"Name: {contact.FullName}");

                if (!string.IsNullOrWhiteSpace(contact.PhonePrimary))
                    preview.AppendLine($"Phone: {contact.PhonePrimary}");

                if (!string.IsNullOrWhiteSpace(contact.Email))
                    preview.AppendLine($"Email: {contact.Email}");

                preview.AppendLine();
            }

            if (importPlan.ValidContacts.Count > 5)
            {
                preview.AppendLine(
                    $"...and {importPlan.ValidContacts.Count - 5} more contact(s).");
            }

            if (importPlan.PossibleDuplicates.Count > 0)
            {
                preview.AppendLine();
                preview.AppendLine("POSSIBLE DUPLICATES");
                preview.AppendLine("--------------------------------");

                foreach (var item in importPlan.PossibleDuplicates.Take(5))
                {
                    preview.AppendLine(
                        $"{item.ImportedContact.FullName} may match:");

                    foreach (var match in item.Matches.Take(3))
                    {
                        preview.AppendLine(
                            $"  • {match.ExistingContact.FullName} " +
                            $"({string.Join(", ", match.Reasons)})");
                    }

                    preview.AppendLine();
                }

                if (importPlan.PossibleDuplicates.Count > 5)
                {
                    preview.AppendLine(
                        $"...and {importPlan.PossibleDuplicates.Count - 5} more contact(s) with possible matches.");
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
                importPlan.PossibleDuplicates.Count > 0
                    ? MessageBoxImage.Warning
                    : MessageBoxImage.Information,
                MessageBoxResult.Cancel);

            if (confirmation == MessageBoxResult.Cancel ||
                confirmation == MessageBoxResult.None)
            {
                SetStatus("CSV import cancelled.");
                return;
            }

            if (importPlan.PossibleDuplicates.Count == 0 &&
                confirmation != MessageBoxResult.Yes)
            {
                SetStatus("CSV import cancelled.");
                return;
            }

            // YES: Skip possible duplicates.
            // NO: Import all valid contacts.
            var duplicatePolicy = confirmation == MessageBoxResult.Yes
                ? DuplicateImportPolicy.SkipPossibleDuplicates
                : DuplicateImportPolicy.IncludeAll;

            var summary = importPlan.GetSummary(duplicatePolicy);

            if (summary.ImportedCount == 0)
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

            // Prepare a new list. The current list is only replaced by
            // SaveWorkingCopy after ExcelService.SaveAll succeeds.
            var workingCopy = importPlan
                .MergeWith(_allContacts, duplicatePolicy)
                .ToList();

            SaveWorkingCopy(
                workingCopy,
                null,
                $"Imported {summary.ImportedCount} contact(s). " +
                $"Skipped {summary.SkippedDuplicateCount} possible duplicate(s), " +
                $"{summary.InvalidRowCount} invalid row(s), " +
                $"and {summary.BlankRowCount} blank row(s).");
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
    // TRAY, HOTKEY, QUICK SEARCH AND WORKBOOK WATCHER
    // ============================================================

    private void MainWindow_SourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).EnsureHandle();

        if (!_globalHotkeyService.TryRegister(hwnd, out var errorMessage))
        {
            SetStatus(
                $"Global Quick Search shortcut is unavailable ({errorMessage}). Use the tray menu to search.",
                true);
        }
    }

    private void TrayIconService_OpenRequested(object? sender, EventArgs e) =>
        Dispatcher.Invoke(ShowMainWindow);

    private void TrayIconService_QuickSearchRequested(object? sender, EventArgs e) =>
        Dispatcher.Invoke(ToggleQuickSearch);

    private void TrayIconService_AddContactRequested(object? sender, EventArgs e)
    {
        Dispatcher.Invoke(() =>
        {
            ShowMainWindow();
            BtnAdd_Click(this, new RoutedEventArgs());
        });
    }

    private void TrayIconService_ExitRequested(object? sender, EventArgs e) =>
        Dispatcher.Invoke(ExitKith);

    private void GlobalHotkeyService_HotkeyPressed(object? sender, EventArgs e) =>
        ToggleQuickSearch();

    private void ShowMainWindow()
    {
        if (!IsVisible)
            Show();

        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;

        Activate();
    }

    private void ToggleQuickSearch()
    {
        if (_quickSearchWindow?.IsVisible == true)
        {
            _quickSearchWindow.HideFromUser();
            return;
        }

        _quickSearchWindow ??= new QuickSearchWindow(
            _contactFilterService,
            CopyQuickSearchContact,
            OpenQuickSearchWhatsApp,
            OpenQuickSearchContactInKith);

        _quickSearchWindow.ShowForContacts(_allContacts);
    }

    private void CopyQuickSearchContact(Contact contact)
    {
        var value = QuickSearchService.GetBestCopyableValue(contact);

        if (string.IsNullOrWhiteSpace(value))
        {
            SetStatus("This contact has no phone number or email to copy.", true);
            return;
        }

        CopyToClipboard(value, "contact detail");
    }

    private void OpenQuickSearchWhatsApp(Contact contact)
    {
        var phone = QuickSearchService.GetBestPhone(contact);
        var url = PhoneHelper.GetWhatsAppUrl(phone);

        if (url is null)
        {
            SetStatus("This contact has no valid phone number for WhatsApp.", true);
            return;
        }

        OpenExternal(url);
    }

    private void OpenQuickSearchContactInKith(Contact contact)
    {
        ShowMainWindow();
        SearchBox.Clear();
        CategoryFilterCombo.SelectedItem = AllCategoriesLabel;
        ApplyFilters(contact.Id);
    }

    private void CloseToTrayCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isLoadingSettings)
            return;

        _settingsService.MinimizeToTrayOnClose =
            CloseToTrayCheckBox.IsChecked == true;

        SetStatus(
            _settingsService.MinimizeToTrayOnClose
                ? "Closing Kith will minimize it to the system tray."
                : "Closing Kith will exit the application.");
    }

    private void ThemeComboBox_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (_isLoadingSettings ||
            ThemeComboBox.SelectedValue is not string themeName ||
            !Enum.TryParse<AppTheme>(themeName, ignoreCase: true, out var theme) ||
            !Enum.IsDefined(theme))
        {
            return;
        }

        ApplySelectedTheme(theme);
    }

    private void TrayIconService_ThemeSelected(AppTheme theme)
    {
        Dispatcher.Invoke(() => ApplySelectedTheme(theme));
    }

    private void ThemeService_ThemeChanged(AppTheme theme)
    {
        _trayIconService?.SetCurrentTheme(theme);
    }

    private void ApplySelectedTheme(AppTheme theme)
    {
        ((App)Application.Current).ThemeService.ApplyTheme(theme);
        _settingsService.Theme = theme;
        _trayIconService.SetCurrentTheme(theme);

        if (!string.Equals(
            ThemeComboBox.SelectedValue?.ToString(),
            theme.ToString(),
            StringComparison.Ordinal))
        {
            _isLoadingSettings = true;
            ThemeComboBox.SelectedValue = theme.ToString();
            _isLoadingSettings = false;
        }

        var displayName = theme switch
        {
            AppTheme.EspressoDark => "Espresso Dark",
            AppTheme.ObsidianCopper => "Obsidian & Copper",
            _ => "Warm Paper"
        };

        SetStatus($"Theme switched to {displayName}.");
    }

    private void WorkbookWatcherService_ExternalChangeDetected(object? sender, EventArgs e)
    {
        if (Dispatcher.HasShutdownStarted)
            return;

        _ = Dispatcher.InvokeAsync(() =>
        {
            if (_isExiting)
                return;

            _hasPendingExternalChange = true;
            ExternalChangeBanner.Visibility = Visibility.Visible;
            SetStatus("The Excel workbook changed outside Kith. Reload or review the change before saving.", true);
        });
    }

    private void BtnReloadExternalChanges_Click(object sender, RoutedEventArgs e)
    {
        var selectedId = (ContactsListView.SelectedItem as Contact)?.Id;

        try
        {
            LoadDatabase(_currentDbPath, selectedId);
            SetStatus("Reloaded contacts from the externally updated workbook.");
        }
        catch (Exception ex)
        {
            SetStatus($"Could not reload the updated workbook: {ex.Message}", true);
            MessageBox.Show(
                this,
                ex.Message,
                "Workbook Reload Failed",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void BtnDismissExternalChange_Click(object sender, RoutedEventArgs e)
    {
        // Keep the pending-change flag set so write actions still require confirmation.
        ExternalChangeBanner.Visibility = Visibility.Collapsed;
    }

    private bool ConfirmPendingExternalChange()
    {
        if (!_hasPendingExternalChange)
            return true;

        var result = MessageBox.Show(
            this,
            "The Excel workbook has changed outside Kith.\n\n" +
            "Yes: Reload the latest workbook first (recommended).\n" +
            "No: Continue and overwrite the external changes.\n" +
            "Cancel: Do nothing.",
            "External Workbook Changes",
            MessageBoxButton.YesNoCancel,
            MessageBoxImage.Warning,
            MessageBoxResult.Yes);

        if (result == MessageBoxResult.Yes)
        {
            var selectedId = (ContactsListView.SelectedItem as Contact)?.Id;

            try
            {
                LoadDatabase(_currentDbPath, selectedId);
                SetStatus("Reloaded the externally updated workbook. Retry your action when ready.");
            }
            catch (Exception ex)
            {
                SetStatus($"Could not reload the updated workbook: {ex.Message}", true);
                MessageBox.Show(
                    this,
                    ex.Message,
                    "Workbook Reload Failed",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }

            return false;
        }

        if (result == MessageBoxResult.No)
        {
            _hasPendingExternalChange = false;
            ExternalChangeBanner.Visibility = Visibility.Collapsed;
            return true;
        }

        return false;
    }

    private void ExitKith()
    {
        if (_isExiting)
            return;

        _isExiting = true;
        DisposeApplicationServices();

        if (_quickSearchWindow is not null)
        {
            _quickSearchWindow.Close();
            _quickSearchWindow = null;
        }

        Application.Current.Shutdown();
    }

    private void DisposeApplicationServices()
    {
        _globalHotkeyService.Dispose();
        _workbookWatcherService.Dispose();
        _trayIconService.Dispose();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_isExiting && _settingsService.MinimizeToTrayOnClose)
        {
            e.Cancel = true;
            Hide();

            if (!_trayBalloonShown)
            {
                _trayIconService.ShowCloseToTrayBalloon();
                _trayBalloonShown = true;
            }

            return;
        }

        if (!_isExiting)
        {
            _isExiting = true;
            DisposeApplicationServices();

            if (_quickSearchWindow is not null)
            {
                _quickSearchWindow.Close();
                _quickSearchWindow = null;
            }
        }

        base.OnClosing(e);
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
        StatusDot.SetResourceReference(
            System.Windows.Shapes.Shape.FillProperty,
            isError ? "DangerBrush" : "WhatsAppBrush");
    }
}
