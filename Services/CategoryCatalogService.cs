namespace Kith.Services;

public sealed record CategoryGroup(string Name, IReadOnlyList<string> Categories);

/// <summary>
/// The built-in contact-category catalogue and category-name validation.
/// It has no dependency on WPF or workbook storage.
/// </summary>
public sealed class CategoryCatalogService
{
    public static IReadOnlyList<CategoryGroup> BuiltInGroups { get; } =
    [
        new("Personal",
        [
            "Family", "Friend", "Neighbour", "Emergency"
        ]),
        new("Legal & Court",
        [
            "Advocate", "Senior Counsel", "Junior / Associate", "Opposing Counsel",
            "In-House Legal", "Court Clerk / Mohurir", "Notary / Oath Commissioner",
            "Deed Writer", "Arbitrator / Mediator"
        ]),
        new("Finance, Tax & Compliance",
        [
            "CA", "CS", "CMA", "GST / Tax Consultant", "Bank Manager / RM",
            "Accountant", "Insurance Advisor", "Financial Advisor",
            "Loan / DSA Agent", "Valuer"
        ]),
        new("Corporate & Office",
        [
            "Client", "Founder / Director", "CEO / MD", "Manager / GM", "HR / Admin",
            "Accounts / Billing", "Procurement", "Sales / Business Dev",
            "Nodal / Grievance Officer", "EA / Secretary", "Vendor / Supplier",
            "Head Office", "Registered Office", "Regional Office", "Branch Office",
            "PSU / Bank Circle"
        ]),
        new("Medical & Healthcare",
        [
            "Family Doctor", "Specialist Doctor", "Dentist", "Pharmacist / Chemist",
            "Diagnostic Lab", "Physiotherapist", "Hospital / Ambulance", "Vet"
        ]),
        new("Property, Construction & Tech",
        [
            "Broker / Realtor", "Builder / Contractor", "Architect / Interior",
            "Surveyor", "Society / RWA", "IT / PC Technician", "Developer / Tech",
            "Printer / DTP", "Designer / Photographer"
        ]),
        new("Government & Official",
        [
            "Police / Thana", "Municipal / Ward Office", "Sub-Registrar / BL&LRO",
            "RTO / Licence Agent", "Passport / Visa", "Post / Courier"
        ]),
        new("Home, Travel & Daily Services",
        [
            "Electrician / Plumber", "AC / Appliance Tech", "Broadband / ISP",
            "Auto / Mechanic", "Driver / Cab", "Travel Agent", "Staff / Help",
            "Tutor / Coach", "Local Shop", "Other"
        ])
    ];

    private static readonly HashSet<string> BuiltInLookup = BuiltInGroups
        .SelectMany(group => group.Categories)
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<string> BuiltInCategories { get; } =
        BuiltInGroups.SelectMany(group => group.Categories).ToArray();

    public static bool IsBuiltIn(string? category) =>
        !string.IsNullOrWhiteSpace(category) &&
        BuiltInLookup.Contains(NormalizeCategoryName(category));

    public static string NormalizeCategoryName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return string.Empty;

        return string.Join(
            " ",
            name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    public static bool IsValidCustomCategoryName(string? name)
    {
        var normalized = NormalizeCategoryName(name);
        return normalized.Length is > 0 and <= 60 &&
               !normalized.Any(char.IsControl);
    }

    public IReadOnlyList<string> BuildCombinedCategories(
        IEnumerable<string> customCategories,
        IEnumerable<string> workbookCategories)
    {
        ArgumentNullException.ThrowIfNull(customCategories);
        ArgumentNullException.ThrowIfNull(workbookCategories);

        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddRange(IEnumerable<string> values)
        {
            foreach (var value in values)
            {
                var normalized = NormalizeCategoryName(value);
                if (normalized.Length > 0 && seen.Add(normalized))
                    result.Add(normalized);
            }
        }

        AddRange(BuiltInCategories);
        AddRange(customCategories.Where(category => !IsBuiltIn(category)));
        AddRange(workbookCategories);

        return result;
    }

    public IReadOnlyList<string> CleanCustomCategories(IEnumerable<string>? categories)
    {
        if (categories is null)
            return Array.Empty<string>();

        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var category in categories)
        {
            var normalized = NormalizeCategoryName(category);
            if (IsValidCustomCategoryName(normalized) &&
                !IsBuiltIn(normalized) &&
                seen.Add(normalized))
            {
                result.Add(normalized);
            }
        }

        return result;
    }
}
