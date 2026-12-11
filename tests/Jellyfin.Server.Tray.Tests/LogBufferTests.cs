using Xunit;

namespace Jellyfin.Server.Tray.Tests;

public class LogBufferTests
{
    [Fact]
    public void ReadNew_ReturnsOnlyUnreadLines()
    {
        var buffer = new LogBuffer(10);
        buffer.Add("1");
        buffer.Add("2");
        Assert.Equal(["1", "2"], buffer.ReadNew());
        Assert.Empty(buffer.ReadNew());

        buffer.Add("3");
        Assert.Equal(["3"], buffer.ReadNew());
    }

    [Fact]
    public void Add_DropsTheOldestLines()
    {
        var buffer = new LogBuffer(2);
        buffer.Add("1");
        buffer.Add("2");
        buffer.Add("3");

        Assert.Equal(["2", "3"], buffer.ReadNew());
        Assert.Equal(["2", "3"], buffer.ReadAll());
    }

    [Fact]
    public void ReadAll_MarksLinesAsRead()
    {
        var buffer = new LogBuffer(10);
        buffer.Add("1");

        Assert.Equal(["1"], buffer.ReadAll());
        Assert.Empty(buffer.ReadNew());
        Assert.Equal(["1"], buffer.ReadAll());
    }
}
