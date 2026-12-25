using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Kith.Models;
using Kith.Services;

namespace Kith.Views;

/// <summary>
/// Reusable in-window settings surface. The host owns layout and presentation;
/// this control raises requests for workbook and import/export operations.
/// </summary>
public partial class SettingsPanel : UserControl
{
    private SettingsService? _settingsService;
    private readonly IsdCodeService _isdCodeService = new();
    private bool _isFilteringIsd;
    private bool _isInitialised;

    public event EventHandler? CloseRequested;
    public event EventHandler? OpenFolderRequested;
    public event EventHandler? OpenDatabaseRequested;
    public event EventHandler? NewDatabaseRequested;
    public event EventHandler? RefreshRequested;
    public event EventHandler? ImportCsvRequested;
    public event EventHandler? ExportCsvRequested;
    public event EventHandler? ImportVCardRequested;
    public event EventHandler? ExportVCardRequested;
    public event EventHandler? NormalizePhoneNumbersRequested;
    public event EventHandler? CheckForUpdatesRequested;

    public SettingsPanel()
    {
        InitializeComponent();
    }

    public void Initialize(SettingsService settingsService, string databasePath)
    {
        ArgumentNullException.ThrowIfNull(settingsService);
        _settingsService = settingsService;

        DefaultIsdCombo.ItemsSource = _isdCodeService.AllCodes;
        DefaultIsdCombo.SelectedItem =
            _isdCodeService.FindByIso2(_settingsService.DefaultIsdIso2) ??
            _isdCodeService.DefaultEntry;
        ConfigureIsdSearch();

        UpdateDatabasePath(databasePath);
        RefreshCustomCategories();
        CurrentVersionText.Text = $"Current version: v{UpdateService.GetCurrentAppVersion()}";
        AutoCheckUpdatesCheckBox.IsChecked = _settingsService.AutoCheckForUpdates;
        UpdateRepositoryTextBox.Text = _settingsService.UpdateRepository;
        UpdateStatusText.Text = "Ready to check for updates.";
        _isInitialised = true;
    }

    public void SetUpdateStatus(string message, bool isChecking = false, bool isError = false)
    {
        UpdateStatusText.Text = message;
        CheckForUpdatesButton.IsEnabled = !isChecking;
        UpdateStatusText.Foreground = (System.Windows.Media.Brush)FindResource(
            isError ? "DangerBrush" : "TextSecondary");
    }

    private void CheckForUpdatesButton_Click(object sender, RoutedEventArgs e)
    {
        if (_settingsService is null) return;
        _settingsService.SkippedUpdateVersion = string.Empty;
        SetUpdateStatus("Checking GitHub Releases...", isChecking: true);
        CheckForUpdatesRequested?.Invoke(this, EventArgs.Empty);
    }

    private void AutoCheckUpdatesCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitialised && _settingsService is not null)
            _settingsService.AutoCheckForUpdates = AutoCheckUpdatesCheckBox.IsChecked == true;
    }

    private void UpdateRepositoryTextBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (!_isInitialised || _settingsService is null) return;
        var requested = UpdateRepositoryTextBox.Text.Trim();
        _settingsService.UpdateRepository = requested;
        UpdateRepositoryTextBox.Text = _settingsService.UpdateRepository;
        UpdateRepositoryFeedback.Text = requested == _settingsService.UpdateRepository
            ? "Release source saved."
            : "Use the GitHub owner/repo format, for example manarshi-stack02/Kith.";
        UpdateRepositoryFeedback.Visibility = Visibility.Visible;
    }

    public void UpdateDatabasePath(string? databasePath)
    {
        DatabasePathText.Text = string.IsNullOrWhiteSpace(databasePath)
            ? "No workbook selected"
            : databasePath;
        DatabasePathText.ToolTip = DatabasePathText.Text;
    }

    public void RefreshCustomCategories()
    {
        if (_settingsService is null)
            return;

        var categories = _settingsService.CustomCategories;
        CustomCategoriesItemsControl.ItemsSource = categories;
        NoCustomCategoriesText.Visibility = categories.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void ConfigureIsdSearch()
    {
        DefaultIsdCombo.Loaded += (_, _) =>
        {
            DefaultIsdCombo.ApplyTemplate();
            if (DefaultIsdCombo.Template.FindName(
                    "PART_EditableTextBox",
                    DefaultIsdCombo) is not TextBox editor)
            {
                return;
            }

            editor.TextChanged += (_, _) =>
            {
                if (_isFilteringIsd)
                    return;

                var query = editor.Text;
                var selected = DefaultIsdCombo.SelectedItem as IsdCodeEntry;
                var results = _isdCodeService.Search(query);

                _isFilteringIsd = true;
                try
                {
                    DefaultIsdCombo.ItemsSource = results;
                    DefaultIsdCombo.SelectedItem =
                        selected is not null && results.Contains(selected)
                            ? selected
                            : null;
                    editor.Text = query;
                    editor.CaretIndex = editor.Text.Length;
                }
                finally
                {
                    _isFilteringIsd = false;
                }
            };
        };
    }

    private void DefaultIsdCombo_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (_isInitialised &&
            !_isFilteringIsd &&
            DefaultIsdCombo.SelectedItem is IsdCodeEntry selected &&
            _settingsService is not null)
        {
            _settingsService.DefaultIsdIso2 = selected.Iso2;
        }
    }

    private void AddCustomCategoryButton_Click(object sender, RoutedEventArgs e) =>
        AddCustomCategory();

    private void NewCustomCategoryTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;

        e.Handled = true;
        AddCustomCategory();
    }

    private void AddCustomCategory()
    {
        if (_settingsService is null)
            return;

        var category = CategoryCatalogService.NormalizeCategoryName(
            NewCustomCategoryTextBox.Text);

        if (!CategoryCatalogService.IsValidCustomCategoryName(category))
        {
            SetCategoryFeedback("Enter a category name of up to 60 characters.", true);
            NewCustomCategoryTextBox.Focus();
            return;
        }

        if (CategoryCatalogService.IsBuiltIn(category))
        {
            SetCategoryFeedback("That category is already included in the built-in catalogue.", false);
            NewCustomCategoryTextBox.Clear();
            return;
        }

        var added = _settingsService.AddCustomCategory(category);
        RefreshCustomCategories();
        NewCustomCategoryTextBox.Clear();
        SetCategoryFeedback(
            added ? $"'{category}' was added."
                  : $"'{category}' is already in your custom categories.",
            !added);
    }

    private void RemoveCustomCategoryButton_Click(object sender, RoutedEventArgs e)
    {
        if (_settingsService is null ||
            sender is not Button { Tag: string category })
        {
            return;
        }

        if (_settingsService.RemoveCustomCategory(category))
        {
            RefreshCustomCategories();
            SetCategoryFeedback(
                $"'{category}' was removed from custom categories. Existing contacts were not changed.",
                false);
        }
    }

    private void SetCategoryFeedback(string message, bool isError)
    {
        CategorySettingsFeedback.Text = message;
        CategorySettingsFeedback.Foreground = (System.Windows.Media.Brush)FindResource(
            isError ? "DangerBrush" : "TextSecondary");
        CategorySettingsFeedback.Visibility = Visibility.Visible;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) =>
        CloseRequested?.Invoke(this, EventArgs.Empty);

    private void OpenFolderButton_Click(object sender, RoutedEventArgs e) =>
        OpenFolderRequested?.Invoke(this, EventArgs.Empty);
    private void OpenDatabaseButton_Click(object sender, RoutedEventArgs e) =>
        OpenDatabaseRequested?.Invoke(this, EventArgs.Empty);
    private void NewDatabaseButton_Click(object sender, RoutedEventArgs e) =>
        NewDatabaseRequested?.Invoke(this, EventArgs.Empty);
    private void RefreshButton_Click(object sender, RoutedEventArgs e) =>
        RefreshRequested?.Invoke(this, EventArgs.Empty);
    private void ImportCsvButton_Click(object sender, RoutedEventArgs e) =>
        ImportCsvRequested?.Invoke(this, EventArgs.Empty);
    private void ExportCsvButton_Click(object sender, RoutedEventArgs e) =>
        ExportCsvRequested?.Invoke(this, EventArgs.Empty);
    private void ImportVCardButton_Click(object sender, RoutedEventArgs e) =>
        ImportVCardRequested?.Invoke(this, EventArgs.Empty);
    private void ExportVCardButton_Click(object sender, RoutedEventArgs e) =>
        ExportVCardRequested?.Invoke(this, EventArgs.Empty);
    private void NormalizePhoneNumbersButton_Click(object sender, RoutedEventArgs e) =>
        NormalizePhoneNumbersRequested?.Invoke(this, EventArgs.Empty);
}
