using LocalExcelContacts.Helpers;
using LocalExcelContacts.Models;
using LocalExcelContacts.Services;
using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.IO;
using System.Net.Mail;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace LocalExcelContacts.Views;

public partial class MainWindow : Window
{
    private const string AllCategoriesLabel = "All Categories";
    private readonly ExcelService _excelService = new();
    private readonly ObservableCollection<Contact> _filteredContacts = new();
    private List<Contact> _allContacts = new();
    private string _currentDbPath = ExcelService.DefaultDatabasePath;
    private bool _isUpdatingFilters;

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
            MessageBox.Show(this, ex.Message, "Database Error", MessageBoxButton.OK, MessageBoxImage.Warning);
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
        SetStatus($"Loaded {_allContacts.Count} contact(s) from {Path.GetFileName(_currentDbPath)}.");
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
            var previous = CategoryFilterCombo.SelectedItem as string ?? AllCategoriesLabel;
            var options = new List<string> { AllCategoriesLabel };
            options.AddRange(_allContacts.Select(c => c.Category)
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(c => c, StringComparer.OrdinalIgnoreCase));
            CategoryFilterCombo.ItemsSource = options;
            CategoryFilterCombo.SelectedItem = options.Contains(previous, StringComparer.OrdinalIgnoreCase)
                ? options.First(o => string.Equals(o, previous, StringComparison.OrdinalIgnoreCase))
                : AllCategoriesLabel;
        }
        finally { _isUpdatingFilters = false; }
    }

    private void ApplyFilters(string? selectId = null)
    {
        var query = SearchBox.Text.Trim();
        var queryDigits = PhoneHelper.DigitsOnly(query);
        var selectedCategory = CategoryFilterCombo.SelectedItem as string ?? AllCategoriesLabel;

        var filtered = _allContacts.Where(c =>
        {
            if (!string.Equals(selectedCategory, AllCategoriesLabel, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(c.Category, selectedCategory, StringComparison.OrdinalIgnoreCase))
                return false;

            if (string.IsNullOrEmpty(query)) return true;

            var textMatch =
                c.FullName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                c.PhonePrimary.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                c.PhoneSecondary.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                c.Email.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                c.Company.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                c.Category.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                c.Address.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                c.Notes.Contains(query, StringComparison.OrdinalIgnoreCase);

            if (textMatch) return true;
            if (queryDigits.Length >= 3)
            {
                return PhoneHelper.DigitsOnly(c.PhonePrimary).Contains(queryDigits) ||
                       PhoneHelper.DigitsOnly(c.PhoneSecondary).Contains(queryDigits);
            }
            return false;
        }).ToList();

        _filteredContacts.Clear();
        foreach (var contact in filtered) _filteredContacts.Add(contact);

        CountText.Text = _filteredContacts.Count == _allContacts.Count
            ? $"{_allContacts.Count} {(_allContacts.Count == 1 ? "contact" : "contacts")}"
            : $"{_filteredContacts.Count} of {_allContacts.Count}";

        var targetId = selectId ?? (ContactsListView.SelectedItem as Contact)?.Id;
        if (!string.IsNullOrEmpty(targetId))
            ContactsListView.SelectedItem = _filteredContacts.FirstOrDefault(c => c.Id == targetId);
        else
            ContactsListView.SelectedItem = _filteredContacts.FirstOrDefault();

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
        SetSectionVisibility(DetailCategoryBadge, DetailCategoryText, contact.Category);
        DetailCompanyText.Text = contact.Company;
        DetailCompanyText.Visibility = string.IsNullOrWhiteSpace(contact.Company) ? Visibility.Collapsed : Visibility.Visible;
        SetSectionVisibility(DetailPhonePrimaryPanel, DetailPhonePrimaryText, contact.PhonePrimary);
        SetSectionVisibility(DetailPhoneSecondaryPanel, DetailPhoneSecondaryText, contact.PhoneSecondary);
        SetSectionVisibility(DetailEmailPanel, DetailEmailText, contact.Email);
        SetSectionVisibility(DetailAddressPanel, DetailAddressText, contact.Address);
        SetSectionVisibility(DetailNotesPanel, DetailNotesText, contact.Notes);
        DetailUpdatedText.Text = $"Last updated: {contact.LastUpdatedDisplay}";
        DetailIdText.Text = $"ID: {contact.Id}";
    }

    private static void SetSectionVisibility(FrameworkElement container, TextBlock textBlock, string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            container.Visibility = Visibility.Collapsed;
        else
        {
            textBlock.Text = value;
            container.Visibility = Visibility.Visible;
        }
    }

    private IEnumerable<string> GetExistingCategories() =>
        _allContacts.Select(c => c.Category).Where(c => !string.IsNullOrWhiteSpace(c));

    private void SaveWorkingCopy(List<Contact> updatedList, string? selectId, string successMessage)
    {
        try
        {
            var backupPath = _excelService.SaveAll(_currentDbPath, updatedList);
            _allContacts = updatedList.OrderBy(c => c.FullName, StringComparer.OrdinalIgnoreCase).ToList();
            RefreshCategoryOptions();
            ApplyFilters(selectId);
            SetStatus($"{successMessage} Backup: {Path.GetFileName(backupPath)}");
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, true);
            MessageBox.Show(this, ex.Message, "Save Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void BtnAdd_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ContactDialog(GetExistingCategories()) { Owner = this };
        if (dialog.ShowDialog() != true || dialog.ResultContact is null) return;

        var workingCopy = _allContacts.Select(c => c.Clone()).ToList();
        var usedIds = new HashSet<string>(workingCopy.Select(c => c.Id), StringComparer.OrdinalIgnoreCase);
        var newContact = dialog.ResultContact;
        newContact.Id = ExcelService.GenerateId(usedIds);
        newContact.LastUpdated = DateTime.Now;
        workingCopy.Add(newContact);
        SaveWorkingCopy(workingCopy, newContact.Id, $"Added {newContact.FullName}.");
    }

    private void BtnEdit_Click(object sender, RoutedEventArgs e) => EditSelectedContact();

    private void ContactsListView_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ContactsListView.SelectedItem is Contact) EditSelectedContact();
    }

    private void EditSelectedContact()
    {
        if (ContactsListView.SelectedItem is not Contact selected) return;
        var dialog = new ContactDialog(GetExistingCategories(), selected) { Owner = this };
        if (dialog.ShowDialog() != true || dialog.ResultContact is null) return;

        var workingCopy = _allContacts.Select(c => c.Clone()).ToList();
        var index = workingCopy.FindIndex(c => c.Id == selected.Id);
        if (index < 0) return;
        workingCopy[index] = dialog.ResultContact;
        SaveWorkingCopy(workingCopy, dialog.ResultContact.Id, $"Updated {dialog.ResultContact.FullName}.");
    }

    private void BtnDelete_Click(object sender, RoutedEventArgs e)
    {
        if (ContactsListView.SelectedItem is not Contact selected) return;
        var confirm = MessageBox.Show(this,
            $"Delete \"{selected.FullName}\" from {Path.GetFileName(_currentDbPath)}?",
            "Confirm Delete", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        var workingCopy = _allContacts.Where(c => c.Id != selected.Id).Select(c => c.Clone()).ToList();
        SaveWorkingCopy(workingCopy, null, $"Deleted {selected.FullName}.");
    }

    private void BtnOpenDb_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Open Excel Contacts Database",
            Filter = "Excel Workbook (*.xlsx)|*.xlsx",
            InitialDirectory = Path.GetDirectoryName(_currentDbPath)
        };
        if (dialog.ShowDialog(this) != true) return;
        try { LoadDatabase(dialog.FileName); }
        catch (Exception ex)
        {
            SetStatus(ex.Message, true);
            MessageBox.Show(this, ex.Message, "Open Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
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
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            _excelService.SaveAll(dialog.FileName, Array.Empty<Contact>());
            LoadDatabase(dialog.FileName);
            SetStatus($"Created new database: {Path.GetFileName(dialog.FileName)}.");
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, true);
            MessageBox.Show(this, ex.Message, "Create Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void BtnRefresh_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var selectedId = (ContactsListView.SelectedItem as Contact)?.Id;
            LoadDatabase(_currentDbPath, selectedId);
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, true);
            MessageBox.Show(this, ex.Message, "Refresh Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void BtnCopyPhone1_Click(object sender, RoutedEventArgs e)
    {
        if (ContactsListView.SelectedItem is Contact c) CopyToClipboard(c.PhonePrimary, "Primary phone");
    }

    private void BtnCopyPhone2_Click(object sender, RoutedEventArgs e)
    {
        if (ContactsListView.SelectedItem is Contact c) CopyToClipboard(c.PhoneSecondary, "Secondary phone");
    }

    private void BtnCopyEmail_Click(object sender, RoutedEventArgs e)
    {
        if (ContactsListView.SelectedItem is Contact c) CopyToClipboard(c.Email, "Email address");
    }

    private void BtnWhatsApp_Click(object sender, RoutedEventArgs e)
    {
        if (ContactsListView.SelectedItem is not Contact c) return;
        var url = PhoneHelper.GetWhatsAppUrl(c.PhonePrimary);
        if (url is null)
        {
            SetStatus("Phone number is too short to open WhatsApp.", true);
            return;
        }
        OpenExternal(url);
    }

    private void BtnMailTo_Click(object sender, RoutedEventArgs e)
    {
        if (ContactsListView.SelectedItem is not Contact c) return;
        if (!MailAddress.TryCreate(c.Email.Trim(), out var parsed))
        {
            SetStatus("Email address format looks invalid.", true);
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
                if (!string.IsNullOrEmpty(directory) && Directory.Exists(directory)) OpenExternal(directory);
            }
        }
        catch (Exception ex) { SetStatus($"Could not open folder: {ex.Message}", true); }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (IsLoaded) ApplyFilters();
    }

    private void BtnClearSearch_Click(object sender, RoutedEventArgs e)
    {
        SearchBox.Clear();
        SearchBox.Focus();
    }

    private void CategoryFilterCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded && !_isUpdatingFilters) ApplyFilters();
    }

    private void ContactsListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateDetailPanel(ContactsListView.SelectedItem as Contact);
    }

    private void CopyToClipboard(string value, string label)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        try
        {
            Clipboard.SetText(value);
            SetStatus($"Copied {label}: {value}");
        }
        catch (Exception ex) { SetStatus($"Clipboard unavailable: {ex.Message}", true); }
    }

    private void OpenExternal(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = target, UseShellExecute = true });
        }
        catch (Exception ex) { SetStatus($"Could not launch target: {ex.Message}", true); }
    }

    private void SetStatus(string message, bool isError = false)
    {
        StatusText.Text = message;
        StatusDot.Fill = isError
            ? new SolidColorBrush(Color.FromRgb(220, 38, 38))
            : new SolidColorBrush(Color.FromRgb(22, 163, 74));
    }
}
