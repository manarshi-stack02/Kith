using System.Globalization;

namespace LocalExcelContacts.Models;

public class Contact
{
    public string Id { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string PhonePrimary { get; set; } = string.Empty;
    public string PhoneSecondary { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Company { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public DateTime LastUpdated { get; set; } = DateTime.Now;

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
        Company = Company, Address = Address, Notes = Notes, LastUpdated = LastUpdated
    };
}
