using Kith.Services;

namespace Kith.Tests;

public sealed class CategoryCatalogServiceTests
{
    private readonly CategoryCatalogService _service = new();

    [Fact]
    public void BuiltInCategories_ContainsTheCompleteRequestedMasterCatalog()
    {
        var expected = new[]
        {
            "Family", "Friend", "Neighbour", "Emergency",
            "Advocate", "Senior Counsel", "Junior / Associate", "Opposing Counsel",
            "In-House Legal", "Court Clerk / Mohurir", "Notary / Oath Commissioner",
            "Deed Writer", "Arbitrator / Mediator",
            "CA", "CS", "CMA", "GST / Tax Consultant", "Bank Manager / RM",
            "Accountant", "Insurance Advisor", "Financial Advisor", "Loan / DSA Agent", "Valuer",
            "Client", "Founder / Director", "CEO / MD", "Manager / GM", "HR / Admin",
            "Accounts / Billing", "Procurement", "Sales / Business Dev",
            "Nodal / Grievance Officer", "EA / Secretary", "Vendor / Supplier",
            "Head Office", "Registered Office", "Regional Office", "Branch Office", "PSU / Bank Circle",
            "Family Doctor", "Specialist Doctor", "Dentist", "Pharmacist / Chemist",
            "Diagnostic Lab", "Physiotherapist", "Hospital / Ambulance", "Vet",
            "Broker / Realtor", "Builder / Contractor", "Architect / Interior",
            "Surveyor", "Society / RWA", "IT / PC Technician", "Developer / Tech",
            "Printer / DTP", "Designer / Photographer",
            "Police / Thana", "Municipal / Ward Office", "Sub-Registrar / BL&LRO",
            "RTO / Licence Agent", "Passport / Visa", "Post / Courier",
            "Electrician / Plumber", "AC / Appliance Tech", "Broadband / ISP",
            "Auto / Mechanic", "Driver / Cab", "Travel Agent", "Staff / Help",
            "Tutor / Coach", "Local Shop", "Other"
        };

        Assert.Equal(expected.Length, CategoryCatalogService.BuiltInCategories.Count);
        Assert.All(expected, category =>
            Assert.Contains(CategoryCatalogService.BuiltInCategories, item =>
                string.Equals(item, category, StringComparison.OrdinalIgnoreCase)));
        Assert.Equal(8, CategoryCatalogService.BuiltInGroups.Count);
        Assert.True(CategoryCatalogService.IsBuiltIn("  advocate "));
        Assert.False(CategoryCatalogService.IsBuiltIn("My Custom Group"));
    }

    [Fact]
    public void BuildCombinedCategories_MergesGroupsWithCaseInsensitiveDeduplication()
    {
        var combined = _service.BuildCombinedCategories(
            ["My Category", "my category", "  Another  Category "],
            ["Client", "Client", "Workbook Only"]);

        Assert.Equal(1, combined.Count(item => item == "My Category"));
        Assert.Contains("Another Category", combined);
        Assert.Contains("Client", combined);
        Assert.Contains("Workbook Only", combined);
        Assert.Equal("Family", combined[0]);
        var combinedList = combined.ToList();
        Assert.True(combinedList.IndexOf("My Category") < combinedList.IndexOf("Workbook Only"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(" ")]
    public void IsValidCustomCategoryName_RejectsBlankNames(string? name)
    {
        Assert.False(CategoryCatalogService.IsValidCustomCategoryName(name));
    }
}
