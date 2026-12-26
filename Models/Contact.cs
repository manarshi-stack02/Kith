using System.Globalization;
using System.Windows.Media.Imaging;
using Kith.Services;

namespace Kith.Models;

public class Contact
{
    private static readonly ProfilePhotoService PhotoService = new();
    private static readonly AlphabetIndexService IndexKeyService = new();
    private string _photoBase64 = string.Empty;
    private BitmapSource? _photoImage;
    private bool _photoImageDecoded;

    public string Id { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string IndexLetter => IndexKeyService.GetIndexKey(FullName);
    public string PhonePrimary { get; set; } = string.Empty;
    public string PhoneSecondary { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Company { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public DateTime LastUpdated { get; set; } = DateTime.Now;

    public string PhotoBase64
    {
        get => _photoBase64;
        set
        {
            var normalized = value ?? string.Empty;
            if (string.Equals(_photoBase64, normalized, StringComparison.Ordinal))
                return;

            _photoBase64 = normalized;
            _photoImage = null;
            _photoImageDecoded = false;
        }
    }

    public bool HasPhoto => !string.IsNullOrWhiteSpace(PhotoBase64);

    public bool HasDisplayPhoto => PhotoImage is not null;

    /// <summary>
    /// Decoded lazily once per PhotoBase64 value, avoiding repeated Base64
    /// decoding while the contact list scrolls or redraws.
    /// </summary>
    public BitmapSource? PhotoImage
    {
        get
        {
            if (!_photoImageDecoded)
            {
                _photoImage = PhotoService.DecodeBase64ToImage(PhotoBase64);
                _photoImageDecoded = true;
            }

            return _photoImage;
        }
    }

    public string Initials
    {
        get
        {
            if (string.IsNullOrWhiteSpace(FullName)) return "?";
            var parts = FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 1) return parts[0][..1].ToUpperInvariant();
            return $"{char.ToUpperInvariant(parts[0][0])}{char.ToUpperInvariant(parts[^1][0])}";
        }
    }

    public string LastUpdatedDisplay =>
        LastUpdated.ToString("dd MMM yyyy, h:mm tt", CultureInfo.GetCultureInfo("en-IN"));

    public Contact Clone() => new()
    {
        Id = Id, FullName = FullName, PhonePrimary = PhonePrimary,
        PhoneSecondary = PhoneSecondary, Email = Email, Category = Category,
        Company = Company, Address = Address, Notes = Notes, LastUpdated = LastUpdated,
        PhotoBase64 = PhotoBase64
    };
}
