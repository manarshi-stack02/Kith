using Kith.Helpers;
using Kith.Models;

namespace Kith.Tests;

public sealed class WindowChromeHelperTests
{
    [Theory]
    [InlineData(0x16, 0x13, 0x11, 0x00111316u)]
    [InlineData(0xC5, 0x58, 0x3B, 0x003B58C5u)]
    public void ToColorRef_UsesBgrByteOrder(byte red, byte green, byte blue, uint expected)
    {
        Assert.Equal(expected, WindowChromeHelper.ToColorRef(red, green, blue));
    }

    [Fact]
    public void IsDarkTheme_ReturnsFalseForWarmPaper() =>
        Assert.False(WindowChromeHelper.IsDarkTheme(AppTheme.WarmPaper));

    [Theory]
    [InlineData(AppTheme.EspressoDark)]
    [InlineData(AppTheme.ObsidianCopper)]
    public void IsDarkTheme_ReturnsTrueForDarkThemes(AppTheme theme) =>
        Assert.True(WindowChromeHelper.IsDarkTheme(theme));
}
