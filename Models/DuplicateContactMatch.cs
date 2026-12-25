namespace Kith.Models;

public sealed record DuplicateContactMatch(
    Contact ExistingContact,
    IReadOnlyList<string> Reasons);