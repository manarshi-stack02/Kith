using Kith.Helpers;
using Kith.Models;
using Kith.Services;
using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Kith.Views;

public partial class ContactPanel : UserControl
{
    private readonly Contact? _existing;
    private readonly ProfilePhotoService _photoService = new();
    private readonly SettingsService _settingsService;
    private readonly IsdCodeService _isdCodeService = new();
    private readonly CategoryCatalogService _categoryCatalog = new();
    private readonly List<string> _workbookCategories;
    private bool _isHandlingSmartPaste;
    private bool _isFilteringIsd;
    private string _photoBase64 = string.Empty;

    public Contact? ResultContact { get; private set; }

    public event Action<Contact>? SaveRequested;
    public event EventHandler? CancelRequested;

    public ContactPanel(
        IEnumerable<string> existingCategories,
        SettingsService settingsService,
        Contact? existing = null)
    {
        ArgumentNullException.ThrowIfNull(existingCategories);
        ArgumentNullException.ThrowIfNull(settingsService);

        InitializeComponent();
        _existing = existing;
        _settingsService = settingsService;
        _photoBase64 = existing?.PhotoBase64 ?? string.Empty;
        _workbookCategories = existingCategories.ToList();

        PrimaryIsdCombo.ItemsSource = _isdCodeService.AllCodes;
        SecondaryIsdCombo.ItemsSource = _isdCodeService.AllCodes;
        ConfigureIsdSearch(PrimaryIsdCombo);
        ConfigureIsdSearch(SecondaryIsdCombo);
        RefreshCategoryOptions();

        if (_existing is not null)
        {
            DialogTitleText.Text = "Edit Contact";
            FullNameBox.Text = _existing.FullName;

            SetPhoneField(
                _existing.PhonePrimary,
                PrimaryIsdCombo,
                PhonePrimaryBox);
            SetPhoneField(
                _existing.PhoneSecondary,
                SecondaryIsdCombo,
                PhoneSecondaryBox);

            EmailBox.Text = _existing.Email;
            CategoryCombo.Text = _existing.Category;
            CompanyBox.Text = _existing.Company;
            AddressBox.Text = _existing.Address;
            NotesBox.Text = _existing.Notes;
        }
        else
        {
            DialogTitleText.Text = "Add Contact";
            SetPhoneField(string.Empty, PrimaryIsdCombo, PhonePrimaryBox);
            SetPhoneField(string.Empty, SecondaryIsdCombo, PhoneSecondaryBox);
        }

        FullNameBox.TextChanged += (_, _) => UpdatePhotoPreview();
        PhonePrimaryBox.TextChanged += (_, _) =>
            HandleSmartPaste(PhonePrimaryBox, PrimaryIsdCombo);
        PhoneSecondaryBox.TextChanged += (_, _) =>
            HandleSmartPaste(PhoneSecondaryBox, SecondaryIsdCombo);

        UpdatePhotoPreview();

        Loaded += (_, _) =>
        {
            FullNameBox.Focus();
            FullNameBox.CaretIndex = FullNameBox.Text.Length;
        };
    }

    private void ConfigureIsdSearch(ComboBox combo)
    {
        combo.Loaded += (_, _) =>
        {
            combo.ApplyTemplate();
            if (combo.Template.FindName("PART_EditableTextBox", combo) is not TextBox editor)
                return;

            editor.TextChanged += (_, _) =>
            {
                if (_isFilteringIsd)
                    return;

                var query = editor.Text;
                var selected = combo.SelectedItem as IsdCodeEntry;
                var results = _isdCodeService.Search(query);

                _isFilteringIsd = true;
                try
                {
                    combo.ItemsSource = results;
                    combo.SelectedItem = selected is not null && results.Contains(selected)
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
                    combo.IsDropDownOpen = true;
                }
            };
        };
    }

    private void RefreshCategoryOptions(string? selectCategory = null)
    {
        var categories = _categoryCatalog.BuildCombinedCategories(
            _settingsService.CustomCategories,
            _workbookCategories);

        CategoryCombo.ItemsSource = categories;

        if (!string.IsNullOrWhiteSpace(selectCategory))
            CategoryCombo.Text = selectCategory;
    }

    private void SetPhoneField(
        string? phone,
        ComboBox isdCombo,
        TextBox localNumberBox)
    {
        var (isd, localNumber) = PhoneHelper.SplitIsdAndNumber(
            phone,
            _isdCodeService.AllCodes,
            _settingsService.DefaultIsdIso2);

        isdCombo.SelectedItem = isd;
        localNumberBox.Text = localNumber;
    }

    private IsdCodeEntry GetSelectedIsd(ComboBox combo)
    {
        if (combo.SelectedItem is IsdCodeEntry selected)
            return selected;

        var typed = combo.Text.Trim();
        var typedMatch = _isdCodeService.FindByIso2(typed) ??
                         _isdCodeService.FindByDialCode(typed) ??
                         _isdCodeService.AllCodes.FirstOrDefault(entry =>
                             string.Equals(entry.Country, typed, StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(entry.DisplayLabel, typed, StringComparison.OrdinalIgnoreCase));

        return typedMatch ??
               _isdCodeService.FindByIso2(_settingsService.DefaultIsdIso2) ??
               _isdCodeService.DefaultEntry;
    }

    private void HandleSmartPaste(TextBox localNumberBox, ComboBox isdCombo)
    {
        if (_isHandlingSmartPaste ||
            !localNumberBox.Text.TrimStart().StartsWith('+'))
        {
            return;
        }

        var raw = localNumberBox.Text.Trim();
        var (matchedIsd, localNumber) = PhoneHelper.SplitIsdAndNumber(
            raw,
            _isdCodeService.AllCodes,
            _settingsService.DefaultIsdIso2);

        // Unknown plus-prefixed text is left untouched. A recognised complete
        // number changes the adjacent country selector and keeps only its local part.
        if (localNumber.Length == 0 ||
            string.Equals(localNumber, raw, StringComparison.Ordinal))
        {
            return;
        }

        _isHandlingSmartPaste = true;
        try
        {
            isdCombo.SelectedItem = matchedIsd;
            localNumberBox.Text = localNumber;
            localNumberBox.CaretIndex = localNumberBox.Text.Length;
        }
        finally
        {
            _isHandlingSmartPaste = false;
        }
    }

    private void UpdatePhotoPreview()
    {
        var image = _photoService.DecodeBase64ToImage(_photoBase64);
        if (image is not null)
        {
            PhotoAvatarPicture.Fill = new System.Windows.Media.ImageBrush(image)
            {
                Stretch = System.Windows.Media.Stretch.UniformToFill
            };
            PhotoAvatarPicture.Visibility = Visibility.Visible;
        }
        else
        {
            PhotoAvatarPicture.SetResourceReference(
                System.Windows.Shapes.Shape.FillProperty,
                "AccentSoftBg");
            PhotoAvatarPicture.Visibility = Visibility.Collapsed;
        }

        PhotoInitialsText.Visibility = image is null
            ? Visibility.Visible
            : Visibility.Collapsed;
        RemovePhotoButton.Visibility = string.IsNullOrWhiteSpace(_photoBase64)
            ? Visibility.Collapsed
            : Visibility.Visible;

        var name = string.IsNullOrWhiteSpace(FullNameBox.Text)
            ? _existing?.FullName ?? string.Empty
            : FullNameBox.Text.Trim();
        var parts = name.Split(
            ' ',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        PhotoInitialsText.Text = parts.Length == 0
            ? "?"
            : parts.Length == 1
                ? parts[0][..1].ToUpperInvariant()
                : $"{char.ToUpperInvariant(parts[0][0])}{char.ToUpperInvariant(parts[^1][0])}";
    }

    private void UploadPhotoButton_Click(object sender, RoutedEventArgs e) =>
        UploadPhoto();

    private void PhotoAvatar_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        UploadPhoto();
    }

    private void UploadPhoto()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose a contact photo",
            Filter = "Image files (*.jpg;*.jpeg;*.png;*.webp;*.bmp)|*.jpg;*.jpeg;*.png;*.webp;*.bmp",
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
            ApplyPhoto(dialog.FileName);
    }

    private void ApplyPhoto(string filePath)
    {
        try
        {
            _photoBase64 = _photoService.ProcessImageFileToBase64(filePath);
            PhotoFeedback.Text = "Photo ready — it will be stored with this contact.";
            PhotoFeedback.Foreground = (System.Windows.Media.Brush)FindResource("WhatsAppBrush");
            PhotoFeedback.Visibility = Visibility.Visible;
            UpdatePhotoPreview();
        }
        catch (Exception ex)
        {
            PhotoFeedback.Text = ex.Message;
            PhotoFeedback.Foreground = (System.Windows.Media.Brush)FindResource("DangerBrush");
            PhotoFeedback.Visibility = Visibility.Visible;
        }
    }

    private void RemovePhotoButton_Click(object sender, RoutedEventArgs e)
    {
        _photoBase64 = string.Empty;
        PhotoFeedback.Text = "Profile photo removed.";
        PhotoFeedback.Foreground = (System.Windows.Media.Brush)FindResource("TextSecondary");
        PhotoFeedback.Visibility = Visibility.Visible;
        UpdatePhotoPreview();
    }

    private string? GetDroppedPhoto(DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop))
            return null;

        return _photoService.TryGetFirstSupportedImagePath(
            e.Data.GetData(DataFormats.FileDrop) as string[]);
    }

    private void PhotoAvatar_DragEnter(object sender, DragEventArgs e) =>
        HandlePhotoDragOver(e);

    private void PhotoAvatar_DragOver(object sender, DragEventArgs e) =>
        HandlePhotoDragOver(e);

    private void HandlePhotoDragOver(DragEventArgs e)
    {
        var valid = GetDroppedPhoto(e) is not null;
        e.Effects = valid ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
        PhotoAvatarScrim.Opacity = valid ? 1 : 0;
        PhotoAvatarCamera.Opacity = valid ? 1 : 0;
        PhotoAvatarDragRing.Opacity = valid ? 1 : 0;
    }

    private void PhotoAvatar_DragLeave(object sender, DragEventArgs e)
    {
        PhotoAvatarDragRing.Opacity = 0;
        PhotoAvatarScrim.Opacity = 0;
        PhotoAvatarCamera.Opacity = 0;
    }

    private void PhotoAvatar_Drop(object sender, DragEventArgs e)
    {
        var path = GetDroppedPhoto(e);
        e.Handled = true;
        e.Effects = path is null ? DragDropEffects.None : DragDropEffects.Copy;
        PhotoAvatarDragRing.Opacity = 0;
        PhotoAvatarScrim.Opacity = 0;
        PhotoAvatarCamera.Opacity = 0;

        if (path is not null)
            ApplyPhoto(path);
    }

    private void AddCustomCategoryButton_Click(object sender, RoutedEventArgs e) =>
        AddCustomCategory();

    private void CustomCategoryBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;

        e.Handled = true;
        AddCustomCategory();
    }

    private void AddCustomCategory()
    {
        var category = CategoryCatalogService.NormalizeCategoryName(CustomCategoryBox.Text);
        if (!CategoryCatalogService.IsValidCustomCategoryName(category))
        {
            SetCustomCategoryFeedback(
                "Enter a category name of up to 60 characters.",
                isError: true);
            CustomCategoryBox.Focus();
            return;
        }

        if (CategoryCatalogService.IsBuiltIn(category))
        {
            RefreshCategoryOptions(category);
            SetCustomCategoryFeedback("This category is already in the built-in catalogue.", isError: false);
            CustomCategoryBox.Clear();
            return;
        }

        var added = _settingsService.AddCustomCategory(category);
        RefreshCategoryOptions(category);
        CustomCategoryBox.Clear();

        SetCustomCategoryFeedback(
            added ? $"'{category}' was saved to your custom categories."
                  : $"'{category}' is already in your custom categories.",
            isError: !added);
    }

    private void SetCustomCategoryFeedback(string message, bool isError)
    {
        CustomCategoryFeedback.Text = message;
        CustomCategoryFeedback.Foreground = (System.Windows.Media.Brush)FindResource(
            isError ? "DangerBrush" : "TextSecondary");
        CustomCategoryFeedback.Visibility = Visibility.Visible;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) =>
        CancelRequested?.Invoke(this, EventArgs.Empty);

    private void CancelButton_Click(object sender, RoutedEventArgs e) =>
        CancelRequested?.Invoke(this, EventArgs.Empty);

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        var fullName = FullNameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(fullName))
        {
            ValidationText.Text = "Please enter a full name before saving.";
            ValidationText.Visibility = Visibility.Visible;
            FullNameBox.Focus();
            return;
        }

        var category = CategoryCatalogService.NormalizeCategoryName(CategoryCombo.Text);
        var knownCategories = _categoryCatalog.BuildCombinedCategories(
            _settingsService.CustomCategories,
            _workbookCategories);

        if (CategoryCatalogService.IsValidCustomCategoryName(category) &&
            !knownCategories.Contains(category, StringComparer.OrdinalIgnoreCase) &&
            !CategoryCatalogService.IsBuiltIn(category))
        {
            _settingsService.AddCustomCategory(category);
        }

        ResultContact = new Contact
        {
            Id = _existing?.Id ?? string.Empty,
            FullName = fullName,
            PhonePrimary = PhoneHelper.CombineIsdAndNumber(
                GetSelectedIsd(PrimaryIsdCombo).DialCode,
                PhonePrimaryBox.Text),
            PhoneSecondary = PhoneHelper.CombineIsdAndNumber(
                GetSelectedIsd(SecondaryIsdCombo).DialCode,
                PhoneSecondaryBox.Text),
            Email = EmailBox.Text.Trim(),
            Category = category,
            Company = CompanyBox.Text.Trim(),
            Address = AddressBox.Text.Trim(),
            Notes = NotesBox.Text.Trim(),
            LastUpdated = DateTime.Now,
            PhotoBase64 = _photoBase64
        };

        SaveRequested?.Invoke(ResultContact);
    }
}
