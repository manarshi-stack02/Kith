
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
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Windows.Media.Imaging;

namespace Kith.Views;

public partial class MainWindow : Window
{
    private sealed class AlphabetIndexGroupComparer : System.Collections.IComparer
    {
        private static readonly AlphabetIndexService IndexService = new();

        public int Compare(object? x, object? y)
        {
            var leftOrder = IndexService.GetBucketOrder(x?.ToString() ?? "#");
            var rightOrder = IndexService.GetBucketOrder(y?.ToString() ?? "#");
            return leftOrder.CompareTo(rightOrder);
        }
    }

    private const string AllCategoriesLabel = "All Categories";
    private const int MaximumDisplayedMatches = 5;

    private readonly SettingsService _settingsService = new();
    private readonly UpdateService _updateService = new();
    private readonly ExcelService _excelService = new();
    private readonly CsvService _csvService = new();
    private readonly VCardService _vCardService = new();
    private readonly QrCodeService _qrCodeService = new();
    private readonly ProfilePhotoService _photoService = new();
    private readonly PhoneNormalizationService _phoneNormalizationService = new();
    private readonly DuplicateService _duplicateService = new();
    private readonly ContactFilterService _contactFilterService = new();
    private readonly AlphabetIndexService _alphabetIndexService = new();
    private readonly CategoryCatalogService _categoryCatalogService = new();
    private readonly ContactShareService _contactShareService = new();
    private readonly ContactStoreService _contactStoreService;
    private readonly WorkbookWatcherService _workbookWatcherService = new();
    private readonly GlobalHotkeyService _globalHotkeyService = new();
    private readonly ObservableCollection<Contact> _filteredContacts = new();
    private readonly ObservableCollection<AlphabetIndexItem> _alphabetIndexItems = new();

    private TrayIconService _trayIconService = null!;
    private QuickSearchWindow? _quickSearchWindow;
    private readonly HashSet<string> _selectedContactIds = new(StringComparer.OrdinalIgnoreCase);
    private List<Contact> _allContacts = new();

    private string _currentDbPath = string.Empty;
    private bool _isUpdatingFilters;
    private bool _isLoadingSettings = true;
    private bool _isSelectionMode;
    private bool _isUpdatingBulkSelection;
    private bool _isAlphabetRailScrubbing;
    private string _activeAlphabetIndex = "A";
    private bool _isSettingsDrawerOpen;
    private bool _isHelpDrawerOpen;
    private bool _isContactDrawerOpen;
    private Contact? _editingContact;
    private bool _hasPendingExternalChange;
    private bool _trayBalloonShown;
    private bool _isExiting;
    private UpdateInfo? _latestUpdate;
    private CancellationTokenSource? _updateCancellation;
    private bool _isUpdateCheckInProgress;

    public MainWindow()
    {
        _contactStoreService = new ContactStoreService(_duplicateService);
        _currentDbPath = _settingsService.DefaultDatabasePath;
        InitializeComponent();

        SettingsPanelControl.Initialize(_settingsService, _currentDbPath);
        HelpPanelControl.CloseRequested += (_, _) => CloseHelpDrawer();
        HelpPanelControl.CopyEmailRequested += (_, _) => CopyHelpEmail();
        HelpPanelControl.CopyEulaRequested += (_, _) => CopyHelpEula();
        HelpPanelControl.EmailSupportRequested += (_, _) =>
            OpenExternal("mailto:adv.manarshi@gmail.com?subject=Kith%20Support");
        SettingsPanelControl.CloseRequested += (_, _) => CloseSettingsDrawer();
        SettingsPanelControl.OpenFolderRequested += (_, _) => BtnOpenFolder_Click(this, new RoutedEventArgs());
        SettingsPanelControl.OpenDatabaseRequested += (_, _) => BtnOpenDb_Click(this, new RoutedEventArgs());
        SettingsPanelControl.NewDatabaseRequested += (_, _) => BtnNewDb_Click(this, new RoutedEventArgs());
        SettingsPanelControl.RefreshRequested += (_, _) => BtnRefresh_Click(this, new RoutedEventArgs());
        SettingsPanelControl.ImportCsvRequested += (_, _) => BtnImportCsv_Click(this, new RoutedEventArgs());
        SettingsPanelControl.ExportCsvRequested += (_, _) => BtnExportCsv_Click(this, new RoutedEventArgs());
        SettingsPanelControl.ImportVCardRequested += (_, _) => BtnImportVCard_Click(this, new RoutedEventArgs());
        SettingsPanelControl.ExportVCardRequested += (_, _) => BtnExportVCard_Click(this, new RoutedEventArgs());
        SettingsPanelControl.NormalizePhoneNumbersRequested += (_, _) => RunPhoneNumberNormalisation();
        SettingsPanelControl.CheckForUpdatesRequested += async (_, _) => await CheckForUpdatesAsync(manual: true);

        ((App)Application.Current).ThemeService.ApplyWindowTitleBar(this);
        ThemeComboBox.SelectedValue = _settingsService.Theme.ToString();

        ContactsListView.ItemsSource = _filteredContacts;
        AlphabetIndexList.ItemsSource = _alphabetIndexItems;
        var alphabetGroupDescription =
            new PropertyGroupDescription(nameof(Contact.IndexLetter))
            {
                CustomSort = new AlphabetIndexGroupComparer()
            };
        CollectionViewSource.GetDefaultView(_filteredContacts)
            .GroupDescriptions.Add(alphabetGroupDescription);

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
        ContentRendered += MainWindow_ContentRendered;
    }

    private void BtnSettings_Click(object sender, RoutedEventArgs e) =>
        OpenSettingsDrawer();

    private void BtnHelp_Click(object sender, RoutedEventArgs e) =>
        OpenHelpDrawer();

    private void OpenHelpDrawer()
    {
        if (_isHelpDrawerOpen)
        {
            CloseHelpDrawer();
            return;
        }

        if (_isSettingsDrawerOpen)
            CloseSettingsDrawer();
        if (_isContactDrawerOpen)
            CloseContactDrawer();

        HelpPanelControl.ResetView();
        _isHelpDrawerOpen = true;
        HelpDrawerOverlay.Visibility = Visibility.Visible;
        HelpDrawerOverlay.Opacity = 0;
        HelpDrawerTranslate.X = 470;

        var duration = TimeSpan.FromMilliseconds(230);
        HelpDrawerOverlay.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0, 1, duration));
        HelpDrawerTranslate.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(470, 0, duration)
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });

        Dispatcher.BeginInvoke(
            DispatcherPriority.Input,
            new Action(() =>
            {
                if (_isHelpDrawerOpen)
                    HelpPanelControl.FocusSearchBox();
            }));
    }

    private void CloseHelpDrawer()
    {
        if (!_isHelpDrawerOpen)
            return;

        var duration = TimeSpan.FromMilliseconds(190);
        var slide = new DoubleAnimation(0, 470, duration)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        var fade = new DoubleAnimation(1, 0, duration);
        fade.Completed += (_, _) =>
        {
            HelpDrawerOverlay.Visibility = Visibility.Collapsed;
            _isHelpDrawerOpen = false;
            HelpPanelControl.ResetView();
        };

        HelpDrawerOverlay.BeginAnimation(UIElement.OpacityProperty, fade);
        HelpDrawerTranslate.BeginAnimation(TranslateTransform.XProperty, slide);
    }

    private void HelpBackdrop_MouseDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        CloseHelpDrawer();
    }

    private void CopyHelpEmail()
    {
        try
        {
            Clipboard.SetText("adv.manarshi@gmail.com");
            SetStatus("Support email copied to clipboard.");
        }
        catch (Exception ex)
        {
            SetStatus($"Could not copy support email: {ex.Message}", true);
        }
    }

    private void CopyHelpEula()
    {
        try
        {
            Clipboard.SetText(HelpPanelControl.EulaText);
            SetStatus("EULA text copied to clipboard.");
        }
        catch (Exception ex)
        {
            SetStatus($"Could not copy EULA text: {ex.Message}", true);
        }
    }

    private void OpenSettingsDrawer()
    {
        if (_isSettingsDrawerOpen)
            return;

        if (_isHelpDrawerOpen)
            CloseHelpDrawer();
        if (_isContactDrawerOpen)
            CloseContactDrawer();

        _isSettingsDrawerOpen = true;
        SettingsPanelControl.RefreshCustomCategories();
        SettingsDrawerOverlay.Visibility = Visibility.Visible;
        SettingsDrawerOverlay.Opacity = 0;
        SettingsDrawerTranslate.X = 440;

        var duration = TimeSpan.FromMilliseconds(230);
        SettingsDrawerOverlay.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0, 1, duration));
        SettingsDrawerTranslate.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(440, 0, duration)
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
    }

    private void CloseSettingsDrawer()
    {
        if (!_isSettingsDrawerOpen)
            return;

        var duration = TimeSpan.FromMilliseconds(190);
        var slide = new DoubleAnimation(0, 440, duration)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        var fade = new DoubleAnimation(1, 0, duration);
        fade.Completed += (_, _) =>
        {
            SettingsDrawerOverlay.Visibility = Visibility.Collapsed;
            _isSettingsDrawerOpen = false;
            SettingsPanelControl.RefreshCustomCategories();
            RefreshCategoryOptions();
        };

        SettingsDrawerOverlay.BeginAnimation(UIElement.OpacityProperty, fade);
        SettingsDrawerTranslate.BeginAnimation(TranslateTransform.XProperty, slide);
    }

    private void SettingsBackdrop_MouseDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        CloseSettingsDrawer();
    }

    private void RunPhoneNumberNormalisation()
    {
        var preview = _phoneNormalizationService.BuildPreview(_allContacts);
        var dialogOwner = this;

        if (preview.Count == 0)
        {
            const string message = "All phone numbers are already formatted.";
            SetStatus(message);
            MessageBox.Show(
                dialogOwner,
                message,
                "Normalise Phone Numbers",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var dialog = new PhoneNormalizeDialog(preview)
        {
            Owner = this
        };

        if (dialog.ShowDialog() != true)
            return;

        var selectedChanges = dialog.SelectedChanges;
        if (selectedChanges.Count == 0)
            return;

        // Reuse Kith's normal external-workbook guard. Choosing Reload cancels
        // this maintenance operation; choosing Overwrite proceeds deliberately.
        if (!ConfirmPendingExternalChange())
            return;

        var updatedContacts = _phoneNormalizationService.ApplyChanges(
            _allContacts,
            selectedChanges);

        var changesApplied = 0;
        foreach (var change in selectedChanges)
        {
            var current = _allContacts.FirstOrDefault(contact =>
                string.Equals(contact.Id, change.ContactId, StringComparison.Ordinal));
            if (current is null)
                continue;

            var currentValue = change.FieldName switch
            {
                "Primary" => current.PhonePrimary,
                "Secondary" => current.PhoneSecondary,
                _ => string.Empty
            };

            if (string.Equals(currentValue, change.OldValue, StringComparison.Ordinal) &&
                !string.Equals(change.OldValue, change.NewValue, StringComparison.Ordinal))
            {
                changesApplied++;
            }
        }

        if (changesApplied == 0)
        {
            SetStatus("No selected phone numbers required a change.");
            return;
        }

        var selectedContactId = (ContactsListView.SelectedItem as Contact)?.Id;

        try
        {
            using (_workbookWatcherService.SuppressInternalWrites())
            {
                _excelService.SaveAll(_currentDbPath, updatedContacts);
            }

            _allContacts = _contactFilterService.SortContacts(updatedContacts).ToList();
            RefreshCategoryOptions();
            ApplyFilters(selectedContactId);

            SetStatus($"Normalised {changesApplied} phone number(s). Backup saved.");
        }
        catch (Exception ex)
        {
            SetStatus($"Phone number normalisation failed: {ex.Message}", true);
            MessageBox.Show(
                dialogOwner,
                ex.Message,
                "Phone Normalisation Failed",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F1)
        {
            e.Handled = true;
            if (_isHelpDrawerOpen)
                CloseHelpDrawer();
            else
                OpenHelpDrawer();
            return;
        }

        if (e.Key == Key.Escape && _isHelpDrawerOpen)
        {
            e.Handled = true;
            CloseHelpDrawer();
            return;
        }

        if (e.Key == Key.Escape && _isSettingsDrawerOpen)
        {
            e.Handled = true;
            CloseSettingsDrawer();
            return;
        }

        if (e.Key == Key.Escape && _isContactDrawerOpen)
        {
            e.Handled = true;
            CloseContactDrawer();
            return;
        }

        if (e.Key == Key.Escape && _isSelectionMode)
        {
            e.Handled = true;
            SetSelectionMode(false);
            return;
        }

        if (e.Key != Key.F5)
            return;

        e.Handled = true;
        BtnRefresh_Click(this, new RoutedEventArgs());
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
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

        if (_settingsService.AutoCheckForUpdates)
        {
            await Task.Delay(TimeSpan.FromSeconds(3));
            if (IsLoaded && !_isExiting)
                await CheckForUpdatesAsync(manual: false);
        }
    }

    private void LoadDatabase(string path, string? preserveSelectedId = null)
    {
        var loaded = _excelService.LoadContacts(path);

        _allContacts = loaded;
        var loadedIds = _allContacts
            .Select(contact => contact.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        _selectedContactIds.RemoveWhere(id => !loadedIds.Contains(id));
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
        SettingsPanelControl.UpdateDatabasePath(_currentDbPath);
    }

    private void RefreshCategoryOptions()
    {
        _isUpdatingFilters = true;

        try
        {
            var previous =
                CategoryFilterCombo.SelectedItem as string ?? AllCategoriesLabel;

            // Only show categories actually present in the loaded workbook.
            var options = _contactFilterService
                .BuildCategoryOptions(_allContacts, AllCategoriesLabel)
                .ToList();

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
        var loadedIds = _allContacts
            .Select(contact => contact.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        _selectedContactIds.RemoveWhere(id => !loadedIds.Contains(id));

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

        RefreshAlphabetIndex();
        RefreshVisibleBulkCheckBoxes();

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
            DetailQrImage.Source = null;
            EmptyStatePanel.Visibility = Visibility.Visible;
            DetailPanel.Visibility = Visibility.Collapsed;
            return;
        }

        EmptyStatePanel.Visibility = Visibility.Collapsed;
        DetailPanel.Visibility = Visibility.Visible;
        Dispatcher.BeginInvoke(
            DispatcherPriority.Loaded,
            new Action(() => DetailPanel.ScrollToTop()));

        AvatarText.Text = contact.Initials;
        if (contact.PhotoImage is BitmapSource detailPhoto)
        {
            DetailAvatarPicture.Fill = new ImageBrush(detailPhoto)
            {
                Stretch = Stretch.UniformToFill
            };
            DetailAvatarPicture.Visibility = Visibility.Visible;
        }
        else
        {
            DetailAvatarPicture.SetResourceReference(
                System.Windows.Shapes.Shape.FillProperty,
                "AccentSoftBg");
            DetailAvatarPicture.Visibility = Visibility.Collapsed;
        }
        AvatarText.Visibility = contact.PhotoImage is null
            ? Visibility.Visible
            : Visibility.Collapsed;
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
        DetailQrImage.Source = CreateQrPreviewImage(contact);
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
        return _categoryCatalogService.BuildCombinedCategories(
            _settingsService.CustomCategories,
            _contactFilterService.GetExistingCategories(_allContacts));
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

    private bool SaveWorkingCopy(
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
            return true;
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
            return false;
        }
    }

    private void BtnAdd_Click(object sender, RoutedEventArgs e)
    {
        if (!ConfirmPendingExternalChange())
            return;

        OpenContactDrawer(existing: null);
    }

    private void BtnEdit_Click(object sender, RoutedEventArgs e) =>
        EditSelectedContact();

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

        OpenContactDrawer(selected);
    }

    private void OpenContactDrawer(Contact? existing)
    {
        if (_isContactDrawerOpen)
            return;

        if (_isHelpDrawerOpen)
            CloseHelpDrawer();
        if (_isSettingsDrawerOpen)
            CloseSettingsDrawer();

        _editingContact = existing;
        var panel = new ContactPanel(GetExistingCategories(), _settingsService, existing);
        panel.SaveRequested += ContactPanel_SaveRequested;
        panel.CancelRequested += (_, _) => CloseContactDrawer();

        ContactDrawerContent.Content = panel;
        ContactDrawerOverlay.Visibility = Visibility.Visible;
        ContactDrawerOverlay.Opacity = 0;
        ContactDrawerTranslate.X = 560;
        _isContactDrawerOpen = true;

        var duration = TimeSpan.FromMilliseconds(230);
        ContactDrawerOverlay.BeginAnimation(
            UIElement.OpacityProperty,
            new DoubleAnimation(0, 1, duration));
        ContactDrawerTranslate.BeginAnimation(
            TranslateTransform.XProperty,
            new DoubleAnimation(560, 0, duration)
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
    }

    private void CloseContactDrawer()
    {
        if (!_isContactDrawerOpen)
            return;

        var duration = TimeSpan.FromMilliseconds(190);
        var slide = new DoubleAnimation(0, 560, duration)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        var fade = new DoubleAnimation(1, 0, duration);
        fade.Completed += (_, _) =>
        {
            ContactDrawerOverlay.Visibility = Visibility.Collapsed;
            ContactDrawerContent.Content = null;
            _editingContact = null;
            _isContactDrawerOpen = false;
            RefreshCategoryOptions();
        };

        ContactDrawerOverlay.BeginAnimation(UIElement.OpacityProperty, fade);
        ContactDrawerTranslate.BeginAnimation(TranslateTransform.XProperty, slide);
    }

    private void ContactBackdrop_MouseDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        CloseContactDrawer();
    }

    private void ContactPanel_SaveRequested(Contact contact)
    {
        if (!ConfirmPendingExternalChange())
            return;

        if (_editingContact is null)
        {
            var duplicates = _duplicateService.FindPotentialDuplicates(contact, _allContacts);
            if (!ConfirmDuplicateSave(contact, duplicates))
            {
                SetStatus("Adding contact not saved. Review the form and try again.");
                return;
            }

            var addMutation = _contactStoreService.PrepareAdd(_allContacts, contact);
            if (SaveWorkingCopy(
                    addMutation.Contacts.ToList(),
                    addMutation.SelectedContactId,
                    addMutation.SuccessMessage))
            {
                CloseContactDrawer();
            }

            return;
        }

        var existingId = _editingContact.Id;
        var potentialDuplicates = _duplicateService.FindPotentialDuplicates(
            contact,
            _allContacts,
            existingId);
        if (!ConfirmDuplicateSave(contact, potentialDuplicates))
        {
            SetStatus("Contact changes not saved. Review the form and try again.");
            return;
        }

        var updateMutation = _contactStoreService.PrepareUpdate(
            _allContacts,
            existingId,
            contact);
        if (updateMutation is null)
            return;

        if (SaveWorkingCopy(
                updateMutation.Contacts.ToList(),
                updateMutation.SelectedContactId,
                updateMutation.SuccessMessage))
        {
            CloseContactDrawer();
        }
    }

    private void BtnDelete_Click(object sender, RoutedEventArgs e)
    {
        if (ContactsListView.SelectedItem is Contact selected)
            DeleteContact(selected);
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
    // CSV / VCARD IMPORT AND EXPORT
    // ============================================================

    private void BtnImportMenu_Click(object sender, RoutedEventArgs e) =>
        OpenToolbarMenu(sender);

    private void BtnExportMenu_Click(object sender, RoutedEventArgs e) =>
        OpenToolbarMenu(sender);

    private static void OpenToolbarMenu(object sender)
    {
        if (sender is not Button button || button.ContextMenu is not { } menu)
            return;

        menu.PlacementTarget = button;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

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
            SetStatus($"Exported {_allContacts.Count} contact(s) to {Path.GetFileName(dialog.FileName)}.");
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
            MessageBox.Show(this, ex.Message, "CSV Export Failed",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnExportVCard_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export All Contacts to vCard",
            Filter = "vCard File (*.vcf)|*.vcf",
            DefaultExt = ".vcf",
            AddExtension = true,
            FileName = Path.GetFileNameWithoutExtension(_currentDbPath) + ".vcf"
        };

        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            _vCardService.ExportToFile(dialog.FileName, _allContacts);
            SetStatus($"Exported {_allContacts.Count} contact(s) to {Path.GetFileName(dialog.FileName)}.");
            MessageBox.Show(
                this,
                $"{_allContacts.Count} contact(s) exported successfully.\n\n{dialog.FileName}",
                "vCard Export Complete",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            SetStatus($"vCard export failed: {ex.Message}", true);
            MessageBox.Show(this, ex.Message, "vCard Export Failed",
                MessageBoxButton.OK, MessageBoxImage.Error);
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
            var importResult = _csvService.ReadContacts(dialog.FileName);
            var plan = _contactStoreService.PrepareCsvImport(_allContacts, importResult);
            var details = new List<string>
            {
                $"CSV data rows: {importResult.DataRows}",
                "Automatically mapped columns: " +
                (importResult.MappedColumns.Count == 0
                    ? "None"
                    : string.Join(", ", importResult.MappedColumns))
            };

            if (importResult.UnrecognizedHeaders.Count > 0)
                details.Add("Unrecognized columns (ignored): " +
                    string.Join(", ", importResult.UnrecognizedHeaders));

            ReviewAndApplyImport(plan, "CSV", dialog.FileName, details);
        }
        catch (Exception ex)
        {
            SetStatus($"CSV import failed: {ex.Message}", true);
            MessageBox.Show(this, ex.Message, "CSV Import Failed",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnImportVCard_Click(object sender, RoutedEventArgs e)
    {
        if (!ConfirmPendingExternalChange())
            return;

        var dialog = new OpenFileDialog
        {
            Title = "Import Contacts from vCard",
            Filter = "vCard File (*.vcf)|*.vcf",
            Multiselect = false
        };

        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            var importResult = _vCardService.ImportFromFile(dialog.FileName);
            var plan = _contactStoreService.PrepareVCardImport(_allContacts, importResult);
            var details = new List<string>
            {
                $"Empty cards skipped: {importResult.SkippedCount}"
            };
            details.AddRange(importResult.Warnings);

            ReviewAndApplyImport(plan, "vCard", dialog.FileName, details);
        }
        catch (Exception ex)
        {
            SetStatus($"vCard import failed: {ex.Message}", true);
            MessageBox.Show(this, ex.Message, "vCard Import Failed",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ReviewAndApplyImport(
        ContactImportPlan plan,
        string sourceLabel,
        string filePath,
        IReadOnlyList<string> details)
    {
        if (plan.ValidContacts.Count == 0)
        {
            var message = details.Count == 0
                ? "No valid contacts were found in the selected file."
                : "No valid contacts were found in the selected file.\n\n" +
                  string.Join("\n", details);

            MessageBox.Show(this, message, $"{sourceLabel} Import",
                MessageBoxButton.OK, MessageBoxImage.Information);
            SetStatus($"No contacts imported from {sourceLabel}.");
            return;
        }

        var review = new ContactImportReviewDialog(
            plan,
            sourceLabel,
            filePath,
            details)
        {
            Owner = this
        };

        if (review.ShowDialog() != true ||
            review.SelectedPolicy is not DuplicateImportPolicy policy)
        {
            SetStatus($"{sourceLabel} import cancelled.");
            return;
        }

        var summary = plan.GetSummary(policy);
        if (summary.ImportedCount == 0)
        {
            MessageBox.Show(
                this,
                "All valid contacts were identified as possible duplicates. Nothing was imported.",
                $"{sourceLabel} Import",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            SetStatus("No contacts imported.");
            return;
        }

        var workingCopy = plan.MergeWith(_allContacts, policy).ToList();
        SaveWorkingCopy(
            workingCopy,
            null,
            $"Imported {summary.ImportedCount} contact(s). " +
            $"Skipped {summary.SkippedDuplicateCount} possible duplicate(s), " +
            $"{summary.InvalidRowCount} invalid row(s), and " +
            $"{summary.BlankRowCount} blank/empty entry(ies).");
    }

    private void BtnQrPreview_Click(object sender, RoutedEventArgs e) =>
        ShowQrDialogForSelectedContact();

    private void BtnShowQr_Click(object sender, RoutedEventArgs e) =>
        ShowQrDialogForSelectedContact();

    private void ShowQrDialogForSelectedContact()
    {
        if (ContactsListView.SelectedItem is not Contact contact)
            return;

        var dialog = new QrCodeDialog(contact) { Owner = this };
        dialog.ShowDialog();
    }

    private void BtnExportSelectedVCard_Click(object sender, RoutedEventArgs e)
    {
        if (ContactsListView.SelectedItem is not Contact contact)
            return;

        var dialog = new SaveFileDialog
        {
            Title = "Export Contact vCard",
            Filter = "vCard File (*.vcf)|*.vcf",
            DefaultExt = ".vcf",
            AddExtension = true,
            FileName = $"{SanitizeFileName(contact.FullName)}.vcf"
        };

        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            _vCardService.ExportToFile(dialog.FileName, [contact]);
            SetStatus($"Exported {contact.FullName} to {Path.GetFileName(dialog.FileName)}.");
        }
        catch (Exception ex)
        {
            SetStatus($"vCard export failed: {ex.Message}", true);
            MessageBox.Show(this, ex.Message, "vCard Export Failed",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private BitmapSource CreateQrPreviewImage(Contact contact)
    {
        var png = _qrCodeService.GenerateContactQrPng(contact, pixelsPerModule: 4);
        using var stream = new MemoryStream(png);
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    private static string SanitizeFileName(string? value)
    {
        var name = string.IsNullOrWhiteSpace(value) ? "Contact" : value.Trim();
        foreach (var invalid in Path.GetInvalidFileNameChars())
            name = name.Replace(invalid, '_');
        return string.IsNullOrWhiteSpace(name) ? "Contact" : name;
    }

    private void DetailAvatar_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        UploadPhotoForSelectedContact();
    }

    private void UploadPhotoForSelectedContact()
    {
        if (ContactsListView.SelectedItem is not Contact selected ||
            !ConfirmPendingExternalChange())
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = "Choose a contact photo",
            Filter = "Image files (*.jpg;*.jpeg;*.png;*.webp;*.bmp)|*.jpg;*.jpeg;*.png;*.webp;*.bmp",
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog(this) == true)
            SavePhotoForContact(selected, dialog.FileName);
    }

    private void SavePhotoForContact(Contact selected, string imagePath)
    {
        if (!ConfirmPendingExternalChange())
            return;

        try
        {
            var updated = selected.Clone();
            updated.PhotoBase64 = _photoService.ProcessImageFileToBase64(imagePath);

            var mutation = _contactStoreService.PrepareUpdate(
                _allContacts,
                selected.Id,
                updated);

            if (mutation is null)
                return;

            SaveWorkingCopy(
                mutation.Contacts.ToList(),
                selected.Id,
                $"Updated profile photo for {selected.FullName}.");
        }
        catch (Exception ex)
        {
            SetStatus($"Could not update profile photo: {ex.Message}", true);
        }
    }

    private string? GetDroppedProfilePhoto(DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop))
            return null;

        return _photoService.TryGetFirstSupportedImagePath(
            e.Data.GetData(DataFormats.FileDrop) as string[]);
    }

    private void DetailAvatar_DragEnter(object sender, DragEventArgs e) =>
        HandleDetailAvatarDragOver(e);

    private void DetailAvatar_DragOver(object sender, DragEventArgs e) =>
        HandleDetailAvatarDragOver(e);

    private void HandleDetailAvatarDragOver(DragEventArgs e)
    {
        var valid = GetDroppedProfilePhoto(e) is not null &&
                    ContactsListView.SelectedItem is Contact;
        e.Effects = valid ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;

        DetailAvatarScrim.Opacity = valid ? 1 : 0;
        DetailAvatarCamera.Opacity = valid ? 1 : 0;
        DetailAvatarDragRing.Opacity = valid ? 1 : 0;
    }

    private void DetailAvatar_DragLeave(object sender, DragEventArgs e)
    {
        DetailAvatarDragRing.Opacity = 0;
        DetailAvatarScrim.Opacity = 0;
        DetailAvatarCamera.Opacity = 0;
    }

    private void DetailAvatar_Drop(object sender, DragEventArgs e)
    {
        var selected = ContactsListView.SelectedItem as Contact;
        var path = GetDroppedProfilePhoto(e);
        var valid = selected is not null && path is not null;

        e.Handled = true;
        e.Effects = valid ? DragDropEffects.Copy : DragDropEffects.None;
        DetailAvatarDragRing.Opacity = 0;
        DetailAvatarScrim.Opacity = 0;
        DetailAvatarCamera.Opacity = 0;

        if (!valid || selected is null || path is null)
            return;

        if (ConfirmPendingExternalChange())
            SavePhotoForContact(selected, path);
    }

    // ============================================================
    // TRAY, HOTKEY, QUICK SEARCH AND WORKBOOK WATCHER
    // ============================================================

    private void MainWindow_SourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).EnsureHandle();

        // Apply once when the HWND is created. It is applied again after the
        // first render because WPF may reset its native icon during startup.
        _ = WindowIconHelper.ApplyExecutableIcon(hwnd);

        if (!_globalHotkeyService.TryRegister(hwnd, out var errorMessage))
        {
            SetStatus(
                $"Global Quick Search shortcut is unavailable ({errorMessage}). Use the tray menu to search.",
                true);
        }
    }


    private void MainWindow_ContentRendered(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        _ = WindowIconHelper.ApplyExecutableIcon(hwnd);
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

        var dialogOwner = this;
        var result = MessageBox.Show(
            dialogOwner,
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
                    dialogOwner,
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


    private async Task CheckForUpdatesAsync(bool manual)
    {
        if (_isUpdateCheckInProgress || _isExiting) return;
        _isUpdateCheckInProgress = true;
        if (manual)
            SettingsPanelControl.SetUpdateStatus("Checking GitHub Releases...", isChecking: true);

        try
        {
            var result = await _updateService.CheckForUpdateAsync(_settingsService.UpdateRepository);
            if (!IsLoaded || _isExiting) return;

            if (result.IsUpdateAvailable && result.Update is not null &&
                !string.Equals(result.Update.LatestVersion, _settingsService.SkippedUpdateVersion,
                    StringComparison.OrdinalIgnoreCase))
            {
                _latestUpdate = result.Update;
                UpdateBannerMessage.Text =
                    $"Kith v{result.Update.LatestVersion} is available (installed: v{result.Update.CurrentVersion}).";
                UpdateDownloadProgressPanel.Visibility = Visibility.Collapsed;
                UpdateIdleActionsPanel.Visibility = Visibility.Visible;
                CancelUpdateButton.Visibility = Visibility.Collapsed;
                UpdateNowButton.IsEnabled = true;
                UpdateAvailableBanner.Visibility = Visibility.Visible;
                SettingsPanelControl.SetUpdateStatus($"Update v{result.Update.LatestVersion} available.");
            }
            else
            {
                UpdateAvailableBanner.Visibility = Visibility.Collapsed;
                _latestUpdate = null;
                SettingsPanelControl.SetUpdateStatus(result.StatusMessage, isError: result.IsError);
            }
        }
        catch (OperationCanceledException)
        {
            if (manual) SettingsPanelControl.SetUpdateStatus("Update check cancelled.");
        }
        catch (Exception ex)
        {
            if (manual) SettingsPanelControl.SetUpdateStatus($"Update check failed: {ex.Message}", isError: true);
        }
        finally
        {
            _isUpdateCheckInProgress = false;
        }
    }

    private void ReleaseNotesButton_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_latestUpdate?.ReleaseNotesUrl))
            OpenExternal(_latestUpdate.ReleaseNotesUrl);
    }

    private void SkipUpdateButton_Click(object sender, RoutedEventArgs e)
    {
        if (_latestUpdate is null) return;
        _settingsService.SkippedUpdateVersion = _latestUpdate.LatestVersion;
        UpdateAvailableBanner.Visibility = Visibility.Collapsed;
        SettingsPanelControl.SetUpdateStatus($"Skipped Kith v{_latestUpdate.LatestVersion}.");
    }

    private void DismissUpdateButton_Click(object sender, RoutedEventArgs e) =>
        UpdateAvailableBanner.Visibility = Visibility.Collapsed;

    private void CancelUpdateButton_Click(object sender, RoutedEventArgs e) =>
        _updateCancellation?.Cancel();

    private async void UpdateNowButton_Click(object sender, RoutedEventArgs e)
    {
        if (_latestUpdate is null) return;

        _updateCancellation?.Dispose();
        _updateCancellation = new CancellationTokenSource();
        UpdateIdleActionsPanel.Visibility = Visibility.Collapsed;
        UpdateDownloadProgressPanel.Visibility = Visibility.Visible;
        CancelUpdateButton.Visibility = Visibility.Visible;
        UpdateNowButton.IsEnabled = false;
        UpdateDownloadProgress.Value = 0;
        UpdateDownloadProgressText.Text = "Downloading & verifying installer... 0%";

        var progress = new Progress<double>(value =>
        {
            UpdateDownloadProgress.Value = value;
            UpdateDownloadProgressText.Text = $"Downloading & verifying installer... {value:0}%";
        });

        try
        {
            var verifiedInstallerPath = await _updateService.DownloadAndVerifyUpdateAsync(
                _latestUpdate, progress, _updateCancellation.Token);

            UpdateDownloadProgress.Value = 100;
            UpdateDownloadProgressText.Text = "Installer verified. Starting Kith Setup...";

            // The signed-off release asset is an Inno Setup installer. Start it
            // before closing Kith; the installer can then safely update the
            // per-user installation without trying to overwrite a running EXE.
            Process.Start(new ProcessStartInfo
            {
                FileName = verifiedInstallerPath,
                UseShellExecute = true
            });

            ExitKith();
        }
        catch (OperationCanceledException)
        {
            UpdateDownloadProgressPanel.Visibility = Visibility.Collapsed;
            UpdateIdleActionsPanel.Visibility = Visibility.Visible;
            CancelUpdateButton.Visibility = Visibility.Collapsed;
            UpdateNowButton.IsEnabled = true;
            UpdateBannerMessage.Text = $"Update v{_latestUpdate.LatestVersion} is ready to download.";
        }
        catch (Exception ex)
        {
            UpdateDownloadProgressPanel.Visibility = Visibility.Collapsed;
            UpdateIdleActionsPanel.Visibility = Visibility.Visible;
            CancelUpdateButton.Visibility = Visibility.Collapsed;
            UpdateNowButton.IsEnabled = true;
            MessageBox.Show(this, $"Kith could not download, verify, or start the installer. Your installed version has not been changed.\\n\\n{ex.Message}",
                "Update Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _updateCancellation?.Dispose();
            _updateCancellation = null;
        }
    }

    private void ExitKith()
    {
        if (_isExiting)
            return;

        _isExiting = true;
        _updateCancellation?.Cancel();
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
    // A-Z + # CONTACT INDEX RAIL
    // ============================================================

    private void RefreshAlphabetIndex()
    {
        var index = _alphabetIndexService.BuildIndex(_filteredContacts);

        _alphabetIndexItems.Clear();
        foreach (var item in index)
            _alphabetIndexItems.Add(item);

        var preferredKey = index.FirstOrDefault(item =>
                item.HasContacts &&
                string.Equals(item.Key, _activeAlphabetIndex, StringComparison.Ordinal))
            ?.Key
            ?? index.FirstOrDefault(item => item.HasContacts)?.Key;

        if (preferredKey is not null)
            SetActiveAlphabetIndex(preferredKey);
        else
        {
            _activeAlphabetIndex = string.Empty;
            AlphabetIndexList.SelectedItem = null;
        }

        AlphabetIndexList.UpdateLayout();
        foreach (var item in _alphabetIndexItems)
        {
            if (AlphabetIndexList.ItemContainerGenerator.ContainerFromItem(item) is ListBoxItem container)
            {
                var noun = item.Count == 1 ? "contact" : "contacts";
                ToolTipService.SetToolTip(container, $"{item.Key} — {item.Count} {noun}");
            }
        }
    }

    private void SetActiveAlphabetIndex(string key)
    {
        if (!_alphabetIndexItems.Any(item =>
                item.HasContacts &&
                string.Equals(item.Key, key, StringComparison.Ordinal)))
        {
            return;
        }

        if (string.Equals(_activeAlphabetIndex, key, StringComparison.Ordinal) &&
            string.Equals(AlphabetIndexList.SelectedValue as string, key, StringComparison.Ordinal))
        {
            return;
        }

        _activeAlphabetIndex = key;
        AlphabetIndexList.SelectedValue = key;
    }

    private void AlphabetRail_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border rail || _filteredContacts.Count == 0)
            return;

        _isAlphabetRailScrubbing = true;
        rail.CaptureMouse();
        UpdateAlphabetIndexFromRailPosition(rail, e.GetPosition(rail), force: true);
        e.Handled = true;
    }

    private void AlphabetRail_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isAlphabetRailScrubbing ||
            e.LeftButton != MouseButtonState.Pressed ||
            sender is not Border rail)
        {
            return;
        }

        UpdateAlphabetIndexFromRailPosition(rail, e.GetPosition(rail));
        e.Handled = true;
    }

    private void AlphabetRail_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isAlphabetRailScrubbing)
            return;

        _isAlphabetRailScrubbing = false;
        if (sender is Border rail && rail.IsMouseCaptured)
            rail.ReleaseMouseCapture();

        e.Handled = true;
    }

    private void UpdateAlphabetIndexFromRailPosition(FrameworkElement rail, Point position, bool force = false)
    {
        if (_alphabetIndexItems.Count == 0 || rail.ActualHeight <= 0)
            return;

        var bucket = (int)Math.Floor(position.Y / rail.ActualHeight * _alphabetIndexItems.Count);
        bucket = Math.Clamp(bucket, 0, _alphabetIndexItems.Count - 1);

        var item = _alphabetIndexItems[bucket];
        if (item.HasContacts &&
            (force || !string.Equals(item.Key, _activeAlphabetIndex, StringComparison.Ordinal)))
        {
            NavigateToAlphabetSection(item.Key);
        }
    }

    private void NavigateToAlphabetSection(string key)
    {
        var firstContact = _filteredContacts.FirstOrDefault(contact =>
            string.Equals(contact.IndexLetter, key, StringComparison.Ordinal));

        if (firstContact is null)
            return;

        SetActiveAlphabetIndex(key);
        ContactsListView.ScrollIntoView(firstContact);

        Dispatcher.BeginInvoke(
            DispatcherPriority.Loaded,
            new Action(() =>
            {
                ContactsListView.UpdateLayout();

                var scrollViewer = FindVisualChild<ScrollViewer>(ContactsListView);
                if (scrollViewer is null)
                    return;

                var groupContainer = FindVisualChildren<GroupItem>(ContactsListView)
                    .FirstOrDefault(groupItem =>
                        groupItem.DataContext is CollectionViewGroup group &&
                        string.Equals(group.Name?.ToString(), key, StringComparison.Ordinal));

                if (groupContainer is not null)
                {
                    try
                    {
                        var groupTop = groupContainer
                            .TransformToAncestor(scrollViewer)
                            .Transform(new Point(0, 0)).Y;

                        scrollViewer.ScrollToVerticalOffset(
                            Math.Max(0, scrollViewer.VerticalOffset + groupTop));
                        return;
                    }
                    catch (InvalidOperationException)
                    {
                        // Fall back to positioning the first contact if the group
                        // container is not connected to the scroll viewer yet.
                    }
                }

                var row = FindVisualChildren<ListViewItem>(ContactsListView)
                    .FirstOrDefault(container =>
                        container.DataContext is Contact contact &&
                        string.Equals(contact.Id, firstContact.Id, StringComparison.OrdinalIgnoreCase));

                if (row is null)
                    return;

                try
                {
                    var rowTop = row.TransformToAncestor(scrollViewer)
                        .Transform(new Point(0, 0)).Y;

                    // Leave room for the compact group header above the first row.
                    scrollViewer.ScrollToVerticalOffset(
                        Math.Max(0, scrollViewer.VerticalOffset + rowTop - 22));
                }
                catch (InvalidOperationException)
                {
                    // The row may have been recycled during a rapid filter change.
                }
            }));
    }

    private void ContactsListView_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (_filteredContacts.Count == 0)
            return;

        var scrollViewer = e.OriginalSource as ScrollViewer
            ?? FindVisualChild<ScrollViewer>(ContactsListView);

        if (scrollViewer is null)
            return;

        var topContact = FindVisualChildren<ListViewItem>(ContactsListView)
            .Select(container =>
            {
                try
                {
                    var top = container.TransformToAncestor(scrollViewer)
                        .Transform(new Point(0, 0)).Y;
                    return (Container: container, Top: (double?)top);
                }
                catch (InvalidOperationException)
                {
                    return (Container: container, Top: (double?)null);
                }
            })
            .Where(item =>
                item.Top.HasValue &&
                item.Container.DataContext is Contact &&
                item.Top.Value + item.Container.ActualHeight > 0 &&
                item.Top.Value < scrollViewer.ActualHeight)
            .OrderBy(item => item.Top)
            .FirstOrDefault();

        if (topContact.Container?.DataContext is Contact contact)
            SetActiveAlphabetIndex(contact.IndexLetter);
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
    // CONTACT MULTI-SELECT AND BULK ACTIONS
    // ============================================================

    private void SelectionModeButton_Click(object sender, RoutedEventArgs e) =>
        SetSelectionMode(!_isSelectionMode);

    private void SetSelectionMode(bool enabled, string? preselectedContactId = null)
    {
        _isSelectionMode = enabled;
        if (!enabled)
            _selectedContactIds.Clear();
        else if (!string.IsNullOrWhiteSpace(preselectedContactId))
            _selectedContactIds.Add(preselectedContactId);

        SelectionModeButton.Content = enabled ? "Done" : "Select";
        SelectionActionsPanel.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        UpdateBulkSelectionUI();
        RefreshVisibleBulkCheckBoxes();
    }

    private void SelectAllClearButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_isSelectionMode)
            return;

        var visibleIds = _filteredContacts.Select(contact => contact.Id).ToList();
        var allVisibleSelected = visibleIds.Count > 0 &&
                                 visibleIds.All(id => _selectedContactIds.Contains(id));

        if (allVisibleSelected)
            _selectedContactIds.Clear();
        else
            _selectedContactIds.UnionWith(visibleIds);

        UpdateBulkSelectionUI();
        RefreshVisibleBulkCheckBoxes();
    }

    private void BulkSelectCheckBox_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox checkBox)
            return;

        _isUpdatingBulkSelection = true;
        try
        {
            checkBox.Visibility = _isSelectionMode ? Visibility.Visible : Visibility.Collapsed;
            checkBox.IsChecked = checkBox.DataContext is Contact contact &&
                                 _selectedContactIds.Contains(contact.Id);
        }
        finally
        {
            _isUpdatingBulkSelection = false;
        }
    }

    private void BulkSelectCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isUpdatingBulkSelection ||
            sender is not CheckBox checkBox ||
            checkBox.DataContext is not Contact contact)
        {
            return;
        }

        if (checkBox.IsChecked == true)
            _selectedContactIds.Add(contact.Id);
        else
            _selectedContactIds.Remove(contact.Id);

        UpdateBulkSelectionUI();
    }

    private void ContactRow_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isSelectionMode ||
            FindAncestor<CheckBox>(e.OriginalSource as DependencyObject) is not null)
        {
            return;
        }

        var listItem = FindAncestor<ListViewItem>(e.OriginalSource as DependencyObject);
        if (listItem?.DataContext is not Contact contact)
            return;

        ToggleBulkContact(contact);
        e.Handled = true;
    }

    private void ToggleBulkContact(Contact contact)
    {
        if (!_isSelectionMode)
            return;

        if (!_selectedContactIds.Add(contact.Id))
            _selectedContactIds.Remove(contact.Id);

        UpdateBulkSelectionUI();
        RefreshVisibleBulkCheckBoxes();
    }

    private void UpdateBulkSelectionUI()
    {
        var count = _selectedContactIds.Count;
        SelectedCountBadge.Text = $"{count} selected";
        BulkShareButton.Content = $"Share ({count})";
        BulkDeleteButton.Content = $"Delete ({count})";
        BulkActionBar.Visibility = _isSelectionMode && count > 0
            ? Visibility.Visible
            : Visibility.Collapsed;

        var visibleIds = _filteredContacts.Select(contact => contact.Id).ToList();
        var allVisibleSelected = visibleIds.Count > 0 &&
                                 visibleIds.All(id => _selectedContactIds.Contains(id));
        SelectAllClearButton.Content = allVisibleSelected ? "Clear" : "Select All";
    }

    private void RefreshVisibleBulkCheckBoxes()
    {
        if (!IsLoaded)
            return;

        ContactsListView.UpdateLayout();
        _isUpdatingBulkSelection = true;
        try
        {
            foreach (var container in FindVisualChildren<ListViewItem>(ContactsListView))
            {
                if (container.DataContext is not Contact item)
                    continue;

                var checkBox = FindVisualChild<CheckBox>(container);
                if (checkBox is null)
                    continue;

                checkBox.Visibility = _isSelectionMode ? Visibility.Visible : Visibility.Collapsed;
                checkBox.IsChecked = _selectedContactIds.Contains(item.Id);
            }
        }
        finally
        {
            _isUpdatingBulkSelection = false;
        }

        UpdateBulkSelectionUI();
    }

    private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(parent);
        for (var index = 0; index < count; index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child is T target)
                return target;

            var nested = FindVisualChild<T>(child);
            if (nested is not null)
                return nested;
        }

        return null;
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject parent)
        where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(parent);
        for (var index = 0; index < count; index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child is T target)
                yield return target;

            foreach (var nested in FindVisualChildren<T>(child))
                yield return nested;
        }
    }

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T target)
                return target;

            current = current is Visual || current is System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }

        return null;
    }

    private void BulkDeleteButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedContactIds.Count == 0 || !ConfirmPendingExternalChange())
            return;

        var selectedContacts = _allContacts
            .Where(contact => _selectedContactIds.Contains(contact.Id))
            .ToList();
        if (selectedContacts.Count == 0)
            return;

        var displayedNames = selectedContacts.Take(5).Select(contact => contact.FullName).ToList();
        var nameText = string.Join(", ", displayedNames);
        if (selectedContacts.Count > displayedNames.Count)
            nameText += $", and {selectedContacts.Count - displayedNames.Count} more";

        var confirm = MessageBox.Show(
            this,
            $"Delete {selectedContacts.Count} selected contacts ({nameText})? A backup will be saved.",
            "Confirm Bulk Delete",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);

        if (confirm != MessageBoxResult.Yes)
            return;

        var result = _contactStoreService.DeleteContacts(_allContacts, _selectedContactIds);
        if (result.RemovedCount == 0)
        {
            SetSelectionMode(false);
            SetStatus("No selected contacts were found.");
            return;
        }

        try
        {
            using (_workbookWatcherService.SuppressInternalWrites())
                _ = _excelService.SaveAll(_currentDbPath, result.Contacts);

            _allContacts = _contactFilterService.SortContacts(result.Contacts).ToList();
            _selectedContactIds.Clear();
            SetSelectionMode(false);
            RefreshCategoryOptions();
            ApplyFilters();
            SetStatus($"Deleted {result.RemovedCount} contact(s). Backup saved.");
        }
        catch (Exception ex)
        {
            SetStatus($"Bulk delete failed: {ex.Message}", true);
            MessageBox.Show(this, ex.Message, "Bulk Delete Failed",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // ============================================================
    // FORMATTED CONTACT SHARING
    // ============================================================

    private static ContactShareFormat ParseShareFormat(object? value) =>
        value is string raw &&
        Enum.TryParse<ContactShareFormat>(raw, ignoreCase: true, out var format) &&
        Enum.IsDefined(format)
            ? format
            : ContactShareFormat.FormattedCard;

    private static string GetShareFormatLabel(ContactShareFormat format) =>
        format switch
        {
            ContactShareFormat.FormattedCard => "Formatted Card",
            ContactShareFormat.NameAndPhone => "Name & Phone Only",
            ContactShareFormat.CompactOneLiner => "Compact One-Liner",
            ContactShareFormat.FullDetails => "Full Details",
            _ => "Formatted Card"
        };

    private void DetailShareButton_Click(object sender, RoutedEventArgs e) =>
        OpenButtonContextMenu(sender);

    private void BulkShareButton_Click(object sender, RoutedEventArgs e) =>
        OpenButtonContextMenu(sender);

    private static void OpenButtonContextMenu(object sender)
    {
        if (sender is not Button button || button.ContextMenu is not ContextMenu menu)
            return;

        menu.PlacementTarget = button;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void DetailShareMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (ContactsListView.SelectedItem is Contact contact)
            CopyContactForSharing(contact, ParseShareFormat((sender as MenuItem)?.Tag));
    }

    private void BulkShareMenuItem_Click(object sender, RoutedEventArgs e)
    {
        var contacts = _allContacts.Where(contact => _selectedContactIds.Contains(contact.Id)).ToList();
        CopyContactsForSharing(contacts, ParseShareFormat((sender as MenuItem)?.Tag));
    }

    private void ContactRowShareMenuItem_Click(object sender, RoutedEventArgs e)
    {
        var contact = GetContextMenuContact(sender);
        if (contact is not null)
            CopyContactForSharing(contact, ParseShareFormat((sender as MenuItem)?.Tag));
    }

    private void ContactRowEditMenuItem_Click(object sender, RoutedEventArgs e)
    {
        var contact = GetContextMenuContact(sender);
        if (contact is null)
            return;

        ContactsListView.SelectedItem =
            _filteredContacts.FirstOrDefault(item => item.Id == contact.Id);
        EditSelectedContact();
    }

    private void ContactRowSelectMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (GetContextMenuContact(sender) is Contact contact)
            SetSelectionMode(true, contact.Id);
    }

    private void ContactRowDeleteMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (GetContextMenuContact(sender) is Contact contact)
            DeleteContact(contact);
    }

    private Contact? GetContextMenuContact(object? sender)
    {
        if (sender is not MenuItem menuItem)
            return null;

        if (menuItem.DataContext is Contact direct)
            return direct;

        DependencyObject? current = menuItem;
        while (current is not null &&
               current.GetType() != typeof(System.Windows.Controls.ContextMenu))
        {
            current = LogicalTreeHelper.GetParent(current) ??
                      VisualTreeHelper.GetParent(current);
        }

        if (current is not System.Windows.Controls.ContextMenu contextMenu)
            return null;

        // PlacementTarget is a UIElement; narrow it to FrameworkElement
        // before reading its DataContext.
        return contextMenu.PlacementTarget is FrameworkElement element
            ? element.DataContext as Contact
            : null;
    }

    private void CopyContactForSharing(Contact contact, ContactShareFormat format)
    {
        var payload = _contactShareService.FormatContact(contact, format);
        if (string.IsNullOrWhiteSpace(payload))
        {
            SetStatus("This contact has no shareable details.", true);
            return;
        }

        try
        {
            Clipboard.SetText(payload);
            _settingsService.LastShareFormat = format;
            SetStatus($"Copied {contact.FullName} ({GetShareFormatLabel(format)}) — paste anywhere to share.");
        }
        catch (Exception ex)
        {
            SetStatus($"Clipboard unavailable: {ex.Message}", true);
        }
    }

    private void CopyContactsForSharing(
        IReadOnlyList<Contact> contacts,
        ContactShareFormat format)
    {
        if (contacts.Count == 0)
            return;

        var payload = _contactShareService.FormatContacts(contacts, format);
        if (string.IsNullOrWhiteSpace(payload))
        {
            SetStatus("The selected contacts have no shareable details.", true);
            return;
        }

        try
        {
            Clipboard.SetText(payload);
            _settingsService.LastShareFormat = format;
            SetStatus($"Copied {contacts.Count} contact(s) ({GetShareFormatLabel(format)}) — paste anywhere to share.");
        }
        catch (Exception ex)
        {
            SetStatus($"Clipboard unavailable: {ex.Message}", true);
        }
    }

    private void DetailExportVCardMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (ContactsListView.SelectedItem is Contact contact)
            ExportContactsAsVCard([contact]);
    }

    private void ContactRowExportVCardMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (GetContextMenuContact(sender) is Contact contact)
            ExportContactsAsVCard([contact]);
    }

    private void ExportContactsAsVCard(IReadOnlyList<Contact> contacts)
    {
        if (contacts.Count == 0)
            return;

        var dialog = new SaveFileDialog
        {
            Title = "Export Contact as vCard",
            Filter = "vCard file (*.vcf)|*.vcf",
            FileName = contacts.Count == 1
                ? $"{SanitizeFileName(contacts[0].FullName)}.vcf"
                : "Kith-Contacts.vcf",
            AddExtension = true,
            DefaultExt = ".vcf"
        };

        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            _vCardService.ExportToFile(dialog.FileName, contacts);
            SetStatus($"Exported {contacts.Count} contact(s) to {Path.GetFileName(dialog.FileName)}.");
        }
        catch (Exception ex)
        {
            SetStatus($"vCard export failed: {ex.Message}", true);
        }
    }

    private void DeleteContact(Contact contact)
    {
        if (!ConfirmPendingExternalChange())
            return;

        var confirm = MessageBox.Show(
            this,
            $"Delete \"{contact.FullName}\" from {Path.GetFileName(_currentDbPath)}?",
            "Confirm Delete",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No);

        if (confirm != MessageBoxResult.Yes)
            return;

        var mutation = _contactStoreService.PrepareDelete(_allContacts, contact.Id, contact.FullName);
        SaveWorkingCopy(mutation.Contacts.ToList(), mutation.SelectedContactId, mutation.SuccessMessage);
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
