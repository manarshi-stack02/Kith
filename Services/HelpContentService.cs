using System.IO;
using System.Reflection;
using System.Text;
using Kith.Models;

namespace Kith.Services;

/// <summary>
/// Provides searchable, UI-independent help content and the embedded licence text.
/// </summary>
public sealed class HelpContentService
{
    private const string MissingEulaMessage =
        "The Kith End-User Licence Agreement could not be loaded because the EULA.txt resource is missing. " +
        "Please reinstall Kith or contact support at adv.manarshi@gmail.com.";

    private static readonly Lazy<string> CachedEulaText = new(LoadEmbeddedEula, true);

    private static readonly IReadOnlyList<ShortcutTip> ShortcutItems =
        Array.AsReadOnly<ShortcutTip>(
        [
            new("Quick-search from any app", "Ctrl + Alt + K"),
            new("Reload Excel workbook", "F5"),
            new("Open Help & FAQs", "F1"),
            new("Close open drawer", "Esc (or click outside)"),
            new("Update profile photo", "Click or drop image on avatar")
        ]);

    private static readonly IReadOnlyList<FaqEntry> FaqItems =
        Array.AsReadOnly<FaqEntry>(
        [
            new(
                "database-location",
                "Database, Excel & Backups",
                "Where are my contacts saved? Is anything uploaded to the cloud?",
                "By default, Kith saves contacts in Contacts.xlsx in your Documents\\Kith folder. You can choose another workbook location. Your contacts stay in your local Excel workbook; Kith has no cloud account or login and does not send your contacts to the Licensor or collect usage telemetry. Open Settings → Open Folder to find the active workbook.",
                ["local", "storage", "privacy", "cloud", "login", "telemetry", "workbook", "folder"]),
            new(
                "excel-external-edit",
                "Database, Excel & Backups",
                "Can I edit Contacts.xlsx directly in Microsoft Excel while Kith is open?",
                "Yes. Save your changes and close the workbook in Excel. Kith watches the selected workbook for external edits and displays a reload banner so you can reload the latest contacts.",
                ["excel", "external", "edit", "reload", "watcher", "sync"]),
            new(
                "backup-recovery",
                "Database, Excel & Backups",
                "What if I accidentally delete or overwrite contacts?",
                "Kith creates rolling .bak.xlsx backup files automatically beside the active workbook when it saves changes. Open Settings → Open Folder to find the workbook and its backups. Keep an independent backup as well.",
                ["backup", "restore", "recover", "bak.xlsx", "delete", "overwrite"]),
            new(
                "multiple-databases",
                "Database, Excel & Backups",
                "Can I keep separate directories (e.g., Office vs Personal)?",
                "Yes. Use Settings → New DB to create a separate contacts workbook, or Settings → Open .xlsx to switch to an existing workbook. You can keep different workbooks for different directories.",
                ["multiple", "database", "office", "personal", "separate", "workbook"]),
            new(
                "profile-photos",
                "Contacts, Photos & Phone Numbers",
                "How do I add or change a contact's profile picture?",
                "In the Add / Edit Contact panel, click the avatar or drag and drop a .jpg, .png, .webp, or .bmp image onto it. Kith crops and compresses the photo and stores it inside the main Excel workbook.",
                ["photo", "picture", "avatar", "image", "jpg", "png", "webp", "bmp", "compressed"]),
            new(
                "international-isd",
                "Contacts, Photos & Phone Numbers",
                "How do ISD codes work for international numbers?",
                "Kith defaults to India (+91) and includes 247 searchable country calling codes. Search by country, ISO code, or dialling code. When you paste a number beginning with +, Kith can automatically switch to the matching country code.",
                ["isd", "international", "country", "calling", "dialling", "india", "+91", "247"]),
            new(
                "normalise-indian-numbers",
                "Contacts, Photos & Phone Numbers",
                "How do I fix old 10-digit numbers without +91?",
                "Open Settings → Normalise Phone Numbers to preview eligible changes. Kith formats Indian mobile numbers as +91 XXXXX XXXXX. STD landlines and international numbers are left untouched.",
                ["normalise", "normalize", "india", "91", "mobile", "phone", "std", "landline"]),
            new(
                "custom-categories",
                "Contacts, Photos & Phone Numbers",
                "How do I add my own custom category?",
                "You can create a category inline while adding or editing a contact, or manage your custom category chips in Settings → Defaults & Custom Categories.",
                ["category", "categories", "custom", "tag", "group"]),
            new(
                "qr-vcard",
                "Sharing, Importing & Bulk Actions",
                "How do I save a contact from Kith to my phone?",
                "Open the contact's QR Contact Card and scan it with your phone. Use Show QR to enlarge the code, or copy the QR image or save it as a PNG. You can also select Export .vcf to create a vCard file for your phone's contacts app.",
                ["qr", "vcard", "vcf", "phone", "save", "export", "png"]),
            new(
                "sharing-contacts",
                "Sharing, Importing & Bulk Actions",
                "How do I copy a contact for WhatsApp, email, or chat?",
                "Use Share on the selected contact or right-click a contact in the list. Choose Formatted Card, Name & Phone, Compact One-Liner, or Full Details. You can also use the WhatsApp button to open a chat with the selected contact.",
                ["share", "sharing", "whatsapp", "email", "chat", "copy", "formatted", "clipboard"]),
            new(
                "import-contacts",
                "Sharing, Importing & Bulk Actions",
                "How do I import contacts from my phone or an old spreadsheet?",
                "Open Settings → Import .vcf to import a vCard from your phone, or Settings → Import CSV for a spreadsheet. Kith reviews possible duplicates and lets you skip, merge, or keep contacts before saving.",
                ["import", "csv", "vcf", "vcard", "spreadsheet", "phone", "duplicate", "merge"]),
            new(
                "bulk-actions",
                "Sharing, Importing & Bulk Actions",
                "How do I share or delete multiple contacts at once?",
                "Click Select above the contact list, tick the contacts you want, then use the bottom Share or Delete actions. Review the selected contacts and confirm before a bulk deletion is saved.",
                ["bulk", "multiple", "select", "share", "delete", "checkbox"]),
            new(
                "close-to-tray",
                "System Tray, Updates & Troubleshooting",
                "Why is Kith still running after I click X?",
                "When Close to Tray is enabled, the X button hides Kith in the Windows system tray so it is ready for the global Ctrl + Alt + K quick-search shortcut. Right-click the Kith tray icon and choose Exit Kith to quit completely.",
                ["tray", "close", "exit", "running", "system tray", "ctrl alt k"]),
            new(
                "updates-data",
                "System Tray, Updates & Troubleshooting",
                "How do updates work? Will updating erase my contacts?",
                "Kith checks the public release repository for newer versions. Before an update is launched, Kith verifies the downloaded installer using the published SHA-256 checksum. The installer updates the application under Program Files; your Contacts.xlsx workbook and settings under %LocalAppData%\\Kith are stored separately and are not intentionally modified.",
                ["update", "updates", "sha256", "checksum", "installer", "contacts", "settings", "data"]),
            new(
                "windows-protected-pc",
                "System Tray, Updates & Troubleshooting",
                "Why did Windows say \"Windows protected your PC\" on first launch?",
                "Kith is distributed without a commercial Microsoft code-signing certificate. On a new PC, Windows SmartScreen may show this warning. If you obtained the installer from the official Kith release page and trust the publisher, select More info → Run anyway to continue.",
                ["smartscreen", "windows protected your pc", "defender", "unsigned", "certificate", "run anyway"])
        ]);

    public IReadOnlyList<ShortcutTip> Shortcuts => ShortcutItems;

    public IReadOnlyList<FaqEntry> AllFaqs => FaqItems;

    /// <summary>
    /// Returns entries matching every search term across category, question,
    /// answer, and keywords. Search is case-insensitive and preserves FAQ order.
    /// </summary>
    public IReadOnlyList<FaqEntry> FilterFaqs(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
            return AllFaqs;

        var terms = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (terms.Length == 0)
            return AllFaqs;

        return AllFaqs
            .Where(faq =>
            {
                var searchableText = string.Join(
                    " ",
                    faq.Category,
                    faq.Question,
                    faq.Answer,
                    string.Join(" ", faq.Keywords));

                return terms.All(term =>
                    searchableText.Contains(term, StringComparison.OrdinalIgnoreCase));
            })
            .ToArray();
    }

    /// <summary>Loads the root EULA.txt embedded in the executing Kith assembly.</summary>
    public string LoadEulaText() => CachedEulaText.Value;

    private static string LoadEmbeddedEula()
    {
        try
        {
            var assembly = typeof(HelpContentService).Assembly;
            var resourceName = assembly.GetManifestResourceNames()
                .FirstOrDefault(name => name.EndsWith("EULA.txt", StringComparison.OrdinalIgnoreCase));

            if (resourceName is null)
                return MissingEulaMessage;

            using var stream = assembly.GetManifestResourceStream(resourceName);
            if (stream is null)
                return MissingEulaMessage;

            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var content = reader.ReadToEnd();
            return string.IsNullOrWhiteSpace(content) ? MissingEulaMessage : content;
        }
        catch
        {
            return MissingEulaMessage;
        }
    }
}
