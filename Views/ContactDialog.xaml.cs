using Kith.Models;
using Kith.Services;
using System.Windows;

namespace Kith.Views;

public partial class ContactDialog : Window
{
    private static readonly string[] DefaultCategories =
    [
        "Client", "Vendor", "Family", "Friend", "Colleague", "Other"
    ];

    private readonly Contact? _existing;
    public Contact? ResultContact { get; private set; }

    public ContactDialog(IEnumerable<string> existingCategories, Contact? existing = null)
    {
        InitializeComponent();
        _existing = existing;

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

        Loaded += (_, _) =>
        {
            FullNameBox.Focus();
            FullNameBox.CaretIndex = FullNameBox.Text.Length;
        };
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
            LastUpdated = DateTime.Now
        };

        DialogResult = true;
    }
}
