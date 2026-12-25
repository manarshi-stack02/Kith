using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Kith.Models;
using Kith.Services;

namespace Kith.Views;

/// <summary>
/// A view-only settings surface. Database and import/export operations are
/// delegated to MainWindow through events. Shared settings are persisted
/// immediately so ContactDialog sees changes made here.
/// </summary>
public partial class SettingsDialog : Window
{
    private readonly SettingsService _settingsService;
    private readonly IsdCodeService _isdCodeService = new();
    private bool _isFilteringIsd;

    public event EventHandler? OpenFolderRequested;
    public event EventHandler? OpenDatabaseRequested;
    public event EventHandler? NewDatabaseRequested;
    public event EventHandler? RefreshRequested;
    public event EventHandler? ImportCsvRequested;
    public event EventHandler? ExportCsvRequested;
    public event EventHandler? ImportVCardRequested;
    public event EventHandler? ExportVCardRequested;
    public event EventHandler? NormalizePhoneNumbersRequested;

    public SettingsDialog(string databasePath, SettingsService settingsService)
    {
        ArgumentNullException.ThrowIfNull(settingsService);

        InitializeComponent();
        _settingsService = settingsService;
        ((App)Application.Current).ThemeService.ApplyWindowTitleBar(this);

        DefaultIsdCombo.ItemsSource = _isdCodeService.AllCodes;
        ConfigureIsdSearch();
        DefaultIsdCombo.SelectedItem =
            _isdCodeService.FindByIso2(_settingsService.DefaultIsdIso2) ??
            _isdCodeService.DefaultEntry;

        UpdateDatabasePath(databasePath);
        RefreshCustomCategories();
    }

    public void UpdateDatabasePath(string? databasePath)
    {
        DatabasePathText.Text = string.IsNullOrWhiteSpace(databasePath)
            ? "No workbook selected"
            : databasePath;
        DatabasePathText.ToolTip = DatabasePathText.Text;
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

            editor.PreviewKeyUp += (_, e) =>
            {
                if (e.Key is Key.Back or Key.Delete ||
                    (e.Key >= Key.A && e.Key <= Key.Z) ||
                    (e.Key >= Key.D0 && e.Key <= Key.D9) ||
                    (e.Key >= Key.NumPad0 && e.Key <= Key.NumPad9))
                {
                    DefaultIsdCombo.IsDropDownOpen = true;
                }
            };
        };
    }

    private void RefreshCustomCategories()
    {
        var categories = _settingsService.CustomCategories;
        CustomCategoriesItemsControl.ItemsSource = categories;
        NoCustomCategoriesText.Visibility = categories.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void DefaultIsdCombo_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (!_isFilteringIsd &&
            DefaultIsdCombo.SelectedItem is IsdCodeEntry selected)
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
        var category = CategoryCatalogService.NormalizeCategoryName(
            NewCustomCategoryTextBox.Text);

        if (!CategoryCatalogService.IsValidCustomCategoryName(category))
        {
            SetCategoryFeedback(
                "Enter a category name of up to 60 characters.",
                isError: true);
            NewCustomCategoryTextBox.Focus();
            return;
        }

        if (CategoryCatalogService.IsBuiltIn(category))
        {
            SetCategoryFeedback(
                "That category is already included in the built-in catalogue.",
                isError: false);
            NewCustomCategoryTextBox.Clear();
            return;
        }

        var added = _settingsService.AddCustomCategory(category);
        RefreshCustomCategories();
        NewCustomCategoryTextBox.Clear();
        SetCategoryFeedback(
            added ? $"'{category}' was added."
                  : $"'{category}' is already in your custom categories.",
            isError: !added);
    }

    private void RemoveCustomCategoryButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string category })
            return;

        if (_settingsService.RemoveCustomCategory(category))
        {
            RefreshCustomCategories();
            SetCategoryFeedback(
                $"'{category}' was removed from custom categories. Existing contacts were not changed.",
                isError: false);
        }
    }

    private void SetCategoryFeedback(string message, bool isError)
    {
        CategorySettingsFeedback.Text = message;
        CategorySettingsFeedback.Foreground = (System.Windows.Media.Brush)FindResource(
            isError ? "DangerBrush" : "TextSecondary");
        CategorySettingsFeedback.Visibility = Visibility.Visible;
    }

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
