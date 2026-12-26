namespace Kith.Models;

public sealed record ShortcutTip(string Action, string ShortcutOrHint);

public sealed record FaqEntry(
    string Id,
    string Category,
    string Question,
    string Answer,
    IReadOnlyList<string> Keywords);
