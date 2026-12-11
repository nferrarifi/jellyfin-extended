using System;
using System.IO;
using Xunit;

namespace Jellyfin.Server.Tray.Tests;

public sealed class ServerSettingsTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("jellyfin-tray-").FullName;

    public void Dispose() => Directory.Delete(_directory, true);

    [Fact]
    public void GetArguments_WithBundledFfmpeg_AddsIt()
    {
        var ffmpeg = Path.Combine(_directory, "ffmpeg.exe");
        File.WriteAllText(ffmpeg, string.Empty);

        Assert.Equal(["--datadir", "data", "--ffmpeg", ffmpeg], ServerSettings.GetArguments(_directory, ["--datadir", "data"]));
    }

    [Theory]
    [InlineData("--ffmpeg", "other.exe")]
    [InlineData("--ffmpeg=other.exe")]
    public void GetArguments_WithOtherFfmpeg_KeepsIt(params string[] arguments)
    {
        File.WriteAllText(Path.Combine(_directory, "ffmpeg.exe"), string.Empty);

        Assert.Equal(arguments, ServerSettings.GetArguments(_directory, arguments));
    }

    [Fact]
    public void GetArguments_WithoutBundledFfmpeg_AddsNothing()
    {
        Assert.Empty(ServerSettings.GetArguments(_directory, []));
    }

    [Theory]
    [InlineData(@"[10:00:00.000] [INF] [1] Main: Config directory path: C:\My Data\config", @"C:\My Data\config")]
    [InlineData(@"[10:00:00.000] [INF] [1] Main: Cache path: C:\cache", null)]
    public void GetConfigDirectory_ReadsTheLogLine(string line, string? expected)
    {
        Assert.Equal(expected, ServerSettings.GetConfigDirectory(line));
    }

    [Theory]
    [InlineData("<InternalHttpPort>8200</InternalHttpPort><BaseUrl>/media</BaseUrl>", "http://localhost:8200/media")]
    [InlineData("<InternalHttpPort>8200</InternalHttpPort><BaseUrl />", "http://localhost:8200/")]
    [InlineData("<InternalHttpPort>nope</InternalHttpPort>", "http://localhost:8096/")]
    [InlineData("<Broken", "http://localhost:8096/")]
    public void GetUrl_UsesTheNetworkSettings(string settings, string expected)
    {
        File.WriteAllText(Path.Combine(_directory, "network.xml"), $"<NetworkConfiguration>{settings}</NetworkConfiguration>");

        Assert.Equal(expected, ServerSettings.GetUrl(_directory).AbsoluteUri);
    }

    [Fact]
    public void GetUrl_WithoutSettings_UsesTheDefault()
    {
        Assert.Equal("http://localhost:8096/", ServerSettings.GetUrl(null).AbsoluteUri);
        Assert.Equal("http://localhost:8096/", ServerSettings.GetUrl(_directory).AbsoluteUri);
    }
}
