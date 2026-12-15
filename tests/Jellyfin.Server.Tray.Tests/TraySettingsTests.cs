using System;
using System.IO;
using Xunit;

namespace Jellyfin.Server.Tray.Tests;

public sealed class TraySettingsTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("jellyfin-tray-").FullName;

    private string SettingsPath => Path.Combine(_directory, "sub", "settings.json");

    public void Dispose() => Directory.Delete(_directory, true);

    [Fact]
    public void Load_MissingFile_ReturnsDefaults()
    {
        Assert.True(TraySettings.Load(SettingsPath).ShowNavigationButtons);
    }

    [Fact]
    public void SaveAndLoad_KeepsSettings()
    {
        var settings = new TraySettings { ShowNavigationButtons = false };

        Assert.True(settings.Save(SettingsPath));

        Assert.False(TraySettings.Load(SettingsPath).ShowNavigationButtons);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{\"ShowNavigationButtons\": \"maybe\"}")]
    public void Load_DamagedFile_ReturnsDefaults(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, content);

        Assert.True(TraySettings.Load(SettingsPath).ShowNavigationButtons);
    }

    [Fact]
    public void Load_UnknownSettings_KeepsKnownOnes()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, "{\"ShowNavigationButtons\": false, \"FromANewerVersion\": 1}");

        Assert.False(TraySettings.Load(SettingsPath).ShowNavigationButtons);
    }
}
