using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Kith.Models;
using Kith.Services;
using Microsoft.Win32;

namespace Kith.Views;

public partial class QrCodeDialog : Window
{
    private readonly Contact _contact;
    private readonly byte[] _pngBytes;
    private readonly VCardService _vCardService;

    public QrCodeDialog(Contact contact)
    {
        ArgumentNullException.ThrowIfNull(contact);

        _contact = contact.Clone();
        _vCardService = new VCardService();

        InitializeComponent();
        ((App)Application.Current).ThemeService.ApplyWindowTitleBar(this);

        _pngBytes = new QrCodeService(_vCardService)
            .GenerateContactQrPng(_contact, pixelsPerModule: 8);

        QrImage.Source = CreateBitmapSource(_pngBytes);
        ContactNameText.Text = _contact.FullName;
        ContactPhoneText.Text = _contact.PhonePrimary;
    }

    private void CopyImageButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetImage(CreateBitmapSource(_pngBytes));
            SetStatus("QR image copied to the clipboard.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                this,
                $"Could not copy the QR image: {ex.Message}",
                "Copy Image Failed",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void SavePngButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Save QR Contact Card",
            Filter = "PNG Image (*.png)|*.png",
            DefaultExt = ".png",
            AddExtension = true,
            FileName = $"{SanitizeFileName(_contact.FullName)}-QR.png"
        };

        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            File.WriteAllBytes(dialog.FileName, _pngBytes);
            SetStatus($"Saved QR image: {Path.GetFileName(dialog.FileName)}");
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                this,
                ex.Message,
                "Save PNG Failed",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void ExportVCardButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export Contact vCard",
            Filter = "vCard File (*.vcf)|*.vcf",
            DefaultExt = ".vcf",
            AddExtension = true,
            FileName = $"{SanitizeFileName(_contact.FullName)}.vcf"
        };

        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            _vCardService.ExportToFile(dialog.FileName, [_contact]);
            SetStatus($"Exported contact: {Path.GetFileName(dialog.FileName)}");
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                this,
                ex.Message,
                "Export vCard Failed",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void SetStatus(string message)
    {
        StatusText.Text = message;
    }

    private static BitmapSource CreateBitmapSource(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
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
}
