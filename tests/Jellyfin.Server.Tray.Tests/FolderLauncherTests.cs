using System;
using System.IO;
using Xunit;

namespace Jellyfin.Server.Tray.Tests;

public sealed class FolderLauncherTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "jellyfin-tray-folder-" + Guid.NewGuid().ToString("N"));

    public FolderLauncherTests()
    {
        Directory.CreateDirectory(_folder);
    }

    [Fact]
    public void TryResolve_ExistingFolder_OpensTheFolder()
    {
        Assert.True(FolderLauncher.TryResolve(_folder, out var target, out var isFile));
        Assert.Equal(_folder, target);
        Assert.False(isFile);
    }

    [Fact]
    public void TryResolve_ExistingFile_ShowsTheFile()
    {
        var file = Path.Combine(_folder, "episode.mkv");
        File.WriteAllText(file, string.Empty);

        Assert.True(FolderLauncher.TryResolve(file, out var target, out var isFile));
        Assert.Equal(file, target);
        Assert.True(isFile);
    }

    [Fact]
    public void TryResolve_DotSegments_AreResolvedBeforeOpening()
    {
        var sub = Path.Combine(_folder, "sub");
        Directory.CreateDirectory(sub);

        Assert.True(FolderLauncher.TryResolve(Path.Combine(sub, ".."), out var target, out _));
        Assert.Equal(_folder, target);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Media")]
    [InlineData(@"..\Media")]
    [InlineData("./Media")]
    [InlineData(@"\\?\C:\Windows")]
    [InlineData(@"\\.\pipe\jellyfin")]
    public void TryResolve_NotAFullPath_IsRefused(string? path)
    {
        Assert.False(FolderLauncher.TryResolve(path, out var target, out _));
        Assert.Empty(target);
    }

    [Fact]
    public void TryResolve_PathThatDoesNotExist_IsRefused()
    {
        Assert.False(FolderLauncher.TryResolve(Path.Combine(_folder, "nothing-here"), out _, out _));
    }

    [Fact]
    public void TryResolve_TooLongPath_IsRefused()
    {
        Assert.False(FolderLauncher.TryResolve(Path.Combine(_folder, new string('a', 2000)), out _, out _));
    }

    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }
}
