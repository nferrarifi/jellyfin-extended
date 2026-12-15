using System;
using System.Drawing;
using System.IO;
using Xunit;

namespace Jellyfin.Server.Tray.Tests;

public sealed class WindowPlacementTests : IDisposable
{
    private static readonly Rectangle[] _screens = [new Rectangle(0, 0, 1920, 1040), new Rectangle(1920, 0, 1280, 984)];

    private readonly string _directory = Directory.CreateTempSubdirectory("jellyfin-tray-").FullName;

    public void Dispose() => Directory.Delete(_directory, true);

    [Fact]
    public void Parse_SavedText_ReturnsSamePlacement()
    {
        var placement = new WindowPlacement(new Rectangle(-100, 50, 1280, 760), true);

        Assert.Equal(placement, WindowPlacement.Parse(placement.ToString()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1,2,3,4")]
    [InlineData("1,2,0,4,False")]
    [InlineData("1,2,3,-4,False")]
    [InlineData("a,2,3,4,False")]
    [InlineData("1,2,3,4,maybe")]
    [InlineData("1,2,3,4,False,6")]
    public void Parse_InvalidText_ReturnsNull(string? text)
    {
        Assert.Null(WindowPlacement.Parse(text));
    }

    [Fact]
    public void SaveAndLoad_KeepsPlacement()
    {
        var path = Path.Combine(_directory, "sub", "window.txt");
        var placement = new WindowPlacement(new Rectangle(10, 20, 800, 600), false);

        placement.Save(path);

        Assert.Equal(placement, WindowPlacement.Load(path));
    }

    [Fact]
    public void Load_MissingFile_ReturnsNull()
    {
        Assert.Null(WindowPlacement.Load(Path.Combine(_directory, "missing.txt")));
    }

    [Theory]
    [InlineData(100, 100, 800, 600)] // On the first screen
    [InlineData(2000, 100, 800, 600)] // On the second screen
    [InlineData(-700, 100, 800, 600)] // Mostly off the left edge, but 100 pixels can still be reached
    public void IsVisibleOn_ReachableWindow_ReturnsTrue(int x, int y, int width, int height)
    {
        Assert.True(new WindowPlacement(new Rectangle(x, y, width, height), false).IsVisibleOn(_screens));
    }

    [Theory]
    [InlineData(3500, 100, 800, 600)] // On a screen that is no longer there
    [InlineData(-750, 100, 800, 600)] // Only 50 pixels on a screen
    [InlineData(100, 1000, 800, 600)] // Only 40 pixels above the bottom
    public void IsVisibleOn_UnreachableWindow_ReturnsFalse(int x, int y, int width, int height)
    {
        Assert.False(new WindowPlacement(new Rectangle(x, y, width, height), false).IsVisibleOn(_screens));
    }
}
