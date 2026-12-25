using System.IO;
using System.Text;
using System.Windows;
using Kith.Services;

namespace Kith.Views;

/// <summary>
/// Shared review surface for CSV and vCard imports. Duplicate detection and
/// merge decisions remain owned by ContactStoreService/ContactImportPlan.
/// </summary>
public partial class ContactImportReviewDialog : Window
{
    public DuplicateImportPolicy? SelectedPolicy { get; private set; }

    public ContactImportReviewDialog(
        ContactImportPlan plan,
        string sourceLabel,
        string filePath,
        IEnumerable<string>? details = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceLabel);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        InitializeComponent();
        ((App)Application.Current).ThemeService.ApplyWindowTitleBar(this);

        DialogTitleText.Text = $"{sourceLabel} import preview";
        DialogSubtitleText.Text = Path.GetFileName(filePath) +
            " — review the contacts and choose how to handle possible duplicates.";
        PreviewTextBox.Text = BuildPreview(plan, sourceLabel, details);

        var hasDuplicates = plan.PossibleDuplicates.Count > 0;
        SkipDuplicatesButton.Visibility = hasDuplicates
            ? Visibility.Visible
            : Visibility.Collapsed;
        SkipDuplicatesButton.IsDefault = hasDuplicates;
        ImportAllButton.IsDefault = !hasDuplicates;
    }

    private static string BuildPreview(
        ContactImportPlan plan,
        string sourceLabel,
        IEnumerable<string>? details)
    {
        var preview = new StringBuilder();
        preview.AppendLine($"{sourceLabel.ToUpperInvariant()} IMPORT SUMMARY");
        preview.AppendLine(new string('-', 44));
        preview.AppendLine($"Valid contacts: {plan.ValidContacts.Count}");
        preview.AppendLine($"Blank entries skipped: {plan.SkippedBlankRows}");
        preview.AppendLine($"Invalid entries skipped: {plan.SkippedInvalidRows}");
        preview.AppendLine($"Possible duplicates: {plan.PossibleDuplicates.Count}");

        var detailLines = details?.Where(line => !string.IsNullOrWhiteSpace(line)).ToList()
            ?? [];
        if (detailLines.Count > 0)
        {
            preview.AppendLine();
            preview.AppendLine("IMPORT DETAILS");
            preview.AppendLine(new string('-', 44));
            foreach (var line in detailLines)
                preview.AppendLine(line);
        }

        preview.AppendLine();
        preview.AppendLine("CONTACT PREVIEW");
        preview.AppendLine(new string('-', 44));

        foreach (var contact in plan.ValidContacts.Take(8))
        {
            preview.AppendLine(string.IsNullOrWhiteSpace(contact.FullName)
                ? "Name: (not supplied)"
                : $"Name: {contact.FullName}");

            if (!string.IsNullOrWhiteSpace(contact.PhonePrimary))
                preview.AppendLine($"Phone: {contact.PhonePrimary}");
            if (!string.IsNullOrWhiteSpace(contact.PhoneSecondary))
                preview.AppendLine($"Alternate: {contact.PhoneSecondary}");
            if (!string.IsNullOrWhiteSpace(contact.Email))
                preview.AppendLine($"Email: {contact.Email}");
            if (!string.IsNullOrWhiteSpace(contact.Company))
                preview.AppendLine($"Company: {contact.Company}");
            preview.AppendLine();
        }

        if (plan.ValidContacts.Count > 8)
            preview.AppendLine($"...and {plan.ValidContacts.Count - 8} more contact(s).");

        if (plan.PossibleDuplicates.Count > 0)
        {
            preview.AppendLine();
            preview.AppendLine("POSSIBLE DUPLICATES");
            preview.AppendLine(new string('-', 44));

            foreach (var duplicate in plan.PossibleDuplicates.Take(8))
            {
                preview.AppendLine(
                    $"{duplicate.ImportedContact.FullName} may match:");
                foreach (var match in duplicate.Matches.Take(3))
                {
                    preview.AppendLine(
                        $"  • {match.ExistingContact.FullName} " +
                        $"({string.Join(", ", match.Reasons)})");
                }
                preview.AppendLine();
            }

            if (plan.PossibleDuplicates.Count > 8)
                preview.AppendLine($"...and {plan.PossibleDuplicates.Count - 8} more possible duplicate(s).");

            preview.AppendLine("Import Without Duplicates skips every contact listed above.");
            preview.AppendLine("Import All includes every valid contact.");
        }
        else
        {
            preview.AppendLine("No possible duplicates were detected.");
        }

        return preview.ToString();
    }

    private void SkipDuplicatesButton_Click(object sender, RoutedEventArgs e)
    {
        SelectedPolicy = DuplicateImportPolicy.SkipPossibleDuplicates;
        DialogResult = true;
    }

    private void ImportAllButton_Click(object sender, RoutedEventArgs e)
    {
        SelectedPolicy = DuplicateImportPolicy.IncludeAll;
        DialogResult = true;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        SelectedPolicy = null;
        DialogResult = false;
    }
}
