using System.Drawing;
using Xunit;

namespace Jellyfin.Server.Tray.Tests;

public class ThemeColorsTests
{
    [Theory]
    [InlineData("#202020", 32, 32, 32)]
    [InlineData("#FFFFFF", 255, 255, 255)]
    [InlineData("#00a4dc", 0, 164, 220)]
    [InlineData("#fff", 255, 255, 255)]
    [InlineData("#1e1e2e80", 30, 30, 46)]
    [InlineData("#f0f8", 255, 0, 255)]
    [InlineData("  #303030  ", 48, 48, 48)]
    [InlineData("rgb(30, 30, 46)", 30, 30, 46)]
    [InlineData("RGBA(239,241,245,0.5)", 239, 241, 245)]
    [InlineData("rgb(100% 0% 50%)", 255, 0, 128)]
    [InlineData("rgb(300, -5, 12.4)", 255, 0, 12)]
    public void TryParse_CssColor_ReadsIt(string value, int red, int green, int blue)
    {
        Assert.True(ThemeColors.TryParse(value, out var color));
        Assert.Equal(Color.FromArgb(red, green, blue), color);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("#12")]
    [InlineData("#12345")]
    [InlineData("#gggggg")]
    [InlineData("#1234567z")]
    [InlineData("202020")]
    [InlineData("darkslategray")]
    [InlineData("rgb(1, 2)")]
    [InlineData("rgb(1, 2, x)")]
    [InlineData("hsl(0, 0%, 12%)")]
    [InlineData("rgb(1, 2, 3")]
    public void TryParse_NotAColorItCanRead_ReturnsFalse(string? value)
    {
        Assert.False(ThemeColors.TryParse(value, out _));
    }

    [Theory]
    [InlineData(32, 32, 32)] // Jellyfin's default dark theme
    [InlineData(0, 0, 0)]
    [InlineData(30, 30, 46)] // Catppuccin Mocha
    [InlineData(0, 82, 147)]
    public void IsDark_DarkColor_ReturnsTrue(int red, int green, int blue)
    {
        Assert.True(ThemeColors.IsDark(Color.FromArgb(red, green, blue)));
    }

    [Theory]
    [InlineData(255, 255, 255)] // Jellyfin's light theme
    [InlineData(239, 241, 245)] // Catppuccin Latte
    [InlineData(0, 164, 220)]
    [InlineData(255, 255, 0)]
    public void IsDark_LightColor_ReturnsFalse(int red, int green, int blue)
    {
        Assert.False(ThemeColors.IsDark(Color.FromArgb(red, green, blue)));
    }

    [Fact]
    public void Default_IsDark()
    {
        Assert.True(ThemeColors.IsDark(ThemeColors.Default));
    }

    [Fact]
    public void ToColorRef_PutsBlueFirst()
    {
        Assert.Equal(0x00CCBBAA, TitleBar.ToColorRef(Color.FromArgb(0xAA, 0xBB, 0xCC)));
    }
}
