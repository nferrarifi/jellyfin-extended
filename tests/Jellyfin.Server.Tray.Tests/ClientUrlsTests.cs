using System;
using Xunit;

namespace Jellyfin.Server.Tray.Tests;

public class ClientUrlsTests
{
    private static readonly Uri _server = new("http://localhost:8096/jellyfin");

    [Theory]
    [InlineData("http://localhost:8096/web/#/home")]
    [InlineData("http://LOCALHOST:8096/Items/1/Download")]
    [InlineData("http://localhost:8096/other")]
    public void IsServerUrl_SameServer_ReturnsTrue(string url)
    {
        Assert.True(ClientUrls.IsServerUrl(_server, ClientUrls.Parse(url)));
    }

    [Theory]
    [InlineData("http://localhost:8920/web/")]
    [InlineData("https://localhost:8096/web/")]
    [InlineData("http://127.0.0.1:8096/web/")]
    [InlineData("https://www.themoviedb.org/movie/1")]
    [InlineData("http://localhost.example.com:8096/")]
    [InlineData("not a url")]
    [InlineData(null)]
    public void IsServerUrl_OtherAddress_ReturnsFalse(string? url)
    {
        Assert.False(ClientUrls.IsServerUrl(_server, ClientUrls.Parse(url)));
    }

    [Theory]
    [InlineData("about:blank", true)]
    [InlineData("data:text/html,hello", true)]
    [InlineData("http://localhost:8096/", false)]
    [InlineData("file:///C:/Windows/win.ini", false)]
    public void IsOwnPage_ReturnsExpected(string url, bool expected)
    {
        Assert.Equal(expected, ClientUrls.IsOwnPage(ClientUrls.Parse(url)));
    }

    [Theory]
    [InlineData("https://www.imdb.com/title/tt0000001", true)]
    [InlineData("http://example.com/", true)]
    [InlineData("mailto:someone@example.com", true)]
    [InlineData("file:///C:/Windows/System32/calc.exe", false)]
    [InlineData("ms-settings:display", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData(null, false)]
    public void CanOpenOutside_ReturnsExpected(string? url, bool expected)
    {
        Assert.Equal(expected, ClientUrls.CanOpenOutside(ClientUrls.Parse(url)));
    }
}
