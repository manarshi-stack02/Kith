using Kith.Models;
using Kith.Services;
using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Kith.Views;

public partial class ContactDialog : Window
{
    private static readonly string[] DefaultCategories =
    [
        "Client", "Vendor", "Family", "Friend", "Colleague", "Other"
    ];

    private readonly Contact? _existing;
    private readonly ProfilePhotoService _photoService = new();
    private string _photoBase64 = string.Empty;

    public Contact? ResultContact { get; private set; }

    public ContactDialog(IEnumerable<string> existingCategories, Contact? existing = null)
    {
        InitializeComponent();
        _existing = existing;
        _photoBase64 = existing?.PhotoBase64 ?? string.Empty;

        ((App)Application.Current).ThemeService.ApplyWindowTitleBar(this);

        var categories = DefaultCategories
            .Concat(existingCategories)
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
            .ToList();

        CategoryCombo.ItemsSource = categories;

        if (_existing is not null)
        {
            Title = "Edit Contact";
            DialogTitleText.Text = "Edit Contact";
            FullNameBox.Text = _existing.FullName;
            PhonePrimaryBox.Text = _existing.PhonePrimary;
            PhoneSecondaryBox.Text = _existing.PhoneSecondary;
            EmailBox.Text = _existing.Email;
            CategoryCombo.Text = _existing.Category;
            CompanyBox.Text = _existing.Company;
            AddressBox.Text = _existing.Address;
            NotesBox.Text = _existing.Notes;
        }
        else
        {
            Title = "Add Contact";
            DialogTitleText.Text = "Add Contact";
        }

        FullNameBox.TextChanged += (_, _) => UpdatePhotoPreview();
        UpdatePhotoPreview();

        Loaded += (_, _) =>
        {
            FullNameBox.Focus();
            FullNameBox.CaretIndex = FullNameBox.Text.Length;
        };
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
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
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

        if (dialog.ShowDialog(this) == true)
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

        ResultContact = new Contact
        {
            Id = _existing?.Id ?? string.Empty,
            FullName = fullName,
            PhonePrimary = PhonePrimaryBox.Text.Trim(),
            PhoneSecondary = PhoneSecondaryBox.Text.Trim(),
            Email = EmailBox.Text.Trim(),
            Category = CategoryCombo.Text.Trim(),
            Company = CompanyBox.Text.Trim(),
            Address = AddressBox.Text.Trim(),
            Notes = NotesBox.Text.Trim(),
            LastUpdated = DateTime.Now,
            PhotoBase64 = _photoBase64
        };

        DialogResult = true;
    }
}
