namespace Kith.Models;

public sealed record IsdCodeEntry(
    string Country,
    string Iso2,
    string DialCode,
    string DisplayLabel);
