using Dex.Services;

namespace Dex.Tests;

public sealed class HelpContentServiceTests
{
    private readonly HelpContentService _service = new();

    [Fact]
    public void Content_HasShortcutsUniqueFaqsAndAllFourCategories()
    {
        Assert.NotEmpty(_service.Shortcuts);
        Assert.Equal(5, _service.Shortcuts.Count);
        Assert.NotEmpty(_service.AllFaqs);
        Assert.Equal(
            _service.AllFaqs.Count,
            _service.AllFaqs.Select(faq => faq.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.All(_service.AllFaqs, faq =>
        {
            Assert.False(string.IsNullOrWhiteSpace(faq.Id));
            Assert.False(string.IsNullOrWhiteSpace(faq.Category));
            Assert.False(string.IsNullOrWhiteSpace(faq.Question));
            Assert.False(string.IsNullOrWhiteSpace(faq.Answer));
        });

        var categories = _service.AllFaqs.Select(faq => faq.Category).Distinct().ToArray();
        Assert.Equal(4, categories.Length);
        Assert.Contains("Database, Excel & Backups", categories);
        Assert.Contains("Contacts, Photos & Phone Numbers", categories);
        Assert.Contains("Sharing, Importing & Bulk Actions", categories);
        Assert.Contains("System Tray, Updates & Troubleshooting", categories);
    }

    [Fact]
    public void FilterFaqs_NullAndWhitespaceReturnAllEntries()
    {
        Assert.Equal(_service.AllFaqs, _service.FilterFaqs(null));
        Assert.Equal(_service.AllFaqs, _service.FilterFaqs("   "));
    }

    [Fact]
    public void FilterFaqs_MatchesBackupAndMultiTermIndiaSearch()
    {
        var backups = _service.FilterFaqs("backup");
        Assert.Contains(backups, faq =>
            faq.Id == "backup-recovery" &&
            faq.Answer.Contains(".bak.xlsx", StringComparison.OrdinalIgnoreCase));

        var india = _service.FilterFaqs("india 91");
        Assert.Contains(india, faq => faq.Id == "international-isd");
        Assert.Contains(india, faq => faq.Id == "normalise-indian-numbers");

        Assert.Empty(_service.FilterFaqs("zzzznotfound"));
    }

    [Fact]
    public void QuickSearchShortcut_UsesCtrlAltD()
    {
        var shortcut = Assert.Single(_service.Shortcuts,
            item => item.Action.Contains("Quick-search", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Ctrl + Alt + D", shortcut.ShortcutOrHint);
    }

    [Fact]
    public void LoadEulaText_ReadsEmbeddedAgreement()
    {
        var text = _service.LoadEulaText();

        Assert.Contains("DEX", text, StringComparison.Ordinal);
        Assert.Contains("End-User Licence Agreement", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Manarshi Kumar Roy", text, StringComparison.Ordinal);
    }
}
