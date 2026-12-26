using Kith.Models;
using Kith.Services;

namespace Kith.Tests;

public sealed class AlphabetIndexServiceTests
{
    private readonly AlphabetIndexService _service = new();

    [Fact]
    public void AllKeys_ContainsExactlyAThroughZFollowedByHash()
    {
        var expected = Enumerable.Range('A', 26)
            .Select(value => ((char)value).ToString())
            .Append("#");

        Assert.Equal(27, AlphabetIndexService.AllKeys.Count);
        Assert.Equal(expected, AlphabetIndexService.AllKeys);
    }

    [Theory]
    [InlineData("Manarshi", "M")]
    [InlineData("  advocate", "A")]
    [InlineData("Élodie", "E")]
    [InlineData("100 Police", "#")]
    [InlineData("+91 98300", "#")]
    [InlineData("@Reception", "#")]
    [InlineData("", "#")]
    [InlineData("   ", "#")]
    [InlineData(null, "#")]
    public void GetIndexKey_MapsNameToLatinLetterOrHash(string? fullName, string expected)
    {
        Assert.Equal(expected, _service.GetIndexKey(fullName));
    }

    [Theory]
    [InlineData("A", 0)]
    [InlineData("M", 12)]
    [InlineData("Z", 25)]
    [InlineData("#", 26)]
    [InlineData("?", 26)]
    public void GetBucketOrder_UsesAThroughZThenHash(string key, int expected)
    {
        Assert.Equal(expected, _service.GetBucketOrder(key));
    }

    [Fact]
    public void SortAlphabetically_SortsLettersFirstAndHashBucketLast()
    {
        var contacts = new[]
        {
            new Contact { Id = "z", FullName = "Zoe" },
            new Contact { Id = "symbol", FullName = "@Desk" },
            new Contact { Id = "m", FullName = "Manarshi" },
            new Contact { Id = "number", FullName = "100 Police" },
            new Contact { Id = "a2", FullName = "advocate", PhonePrimary = "999" },
            new Contact { Id = "a1", FullName = "Advocate", PhonePrimary = "111" },
            new Contact { Id = "a0", FullName = "Aarav" },
            new Contact { Id = "plus", FullName = "+91 98300" }
        };

        var sorted = _service.SortAlphabetically(contacts);

        Assert.Equal(
            new[] { "a0", "a1", "a2", "m", "z", "plus", "number", "symbol" },
            sorted.Select(contact => contact.Id));
    }

    [Fact]
    public void BuildIndex_ReturnsAllBucketsWithExactCountsAndFlags()
    {
        var contacts = new[]
        {
            new Contact { FullName = "Aarav" },
            new Contact { FullName = "advocate" },
            new Contact { FullName = "Manarshi" },
            new Contact { FullName = "Zoe" },
            new Contact { FullName = "100 Police" },
            new Contact { FullName = "+91 98300" }
        };

        var index = _service.BuildIndex(contacts);

        Assert.Equal(27, index.Count);
        Assert.Equal("A", index[0].Key);
        Assert.Equal(2, index[0].Count);
        Assert.True(index[0].HasContacts);
        Assert.Equal("M", index[12].Key);
        Assert.Equal(1, index[12].Count);
        Assert.True(index[12].HasContacts);
        Assert.Equal("Z", index[25].Key);
        Assert.Equal(1, index[25].Count);
        Assert.True(index[25].HasContacts);
        Assert.Equal("#", index[26].Key);
        Assert.Equal(2, index[26].Count);
        Assert.True(index[26].HasContacts);
        Assert.All(index.Where(item => item.Count == 0), item => Assert.False(item.HasContacts));
    }

    [Fact]
    public void BuildIndex_EmptyContactsReturnsAllBucketsDisabled()
    {
        var index = _service.BuildIndex([]);

        Assert.Equal(27, index.Count);
        Assert.All(index, item =>
        {
            Assert.Equal(0, item.Count);
            Assert.False(item.HasContacts);
        });
    }
}
