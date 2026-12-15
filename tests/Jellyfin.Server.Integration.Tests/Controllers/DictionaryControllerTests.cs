using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Jellyfin.Extensions.Json;
using MediaBrowser.Model.Dictionary;
using Xunit;

namespace Jellyfin.Server.Integration.Tests.Controllers;

public sealed class DictionaryControllerTests : IClassFixture<JellyfinApplicationFactory>
{
    private static string? _accessToken;

    private readonly JellyfinApplicationFactory _factory;

    public DictionaryControllerTests(JellyfinApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Lookup_FindsConjugatedWords()
    {
        using var client = await CreateSignedInClientAsync();
        await WaitUntilReadyAsync(client);

        using var response = await client.GetAsync(new Uri("Dictionary/Japanese/Lookup?text=" + Uri.EscapeDataString("今日はテレビを見ないで勉強しました"), UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.StartsWith("dictionary;dur=", Assert.Single(response.Headers.GetValues("Server-Timing")), StringComparison.Ordinal);
        var result = await response.Content.ReadFromJsonAsync<DictionaryLookupResultDto>(JsonDefaults.Options, TestContext.Current.CancellationToken);
        Assert.NotNull(result);
        Assert.Equal(DictionaryStatus.Ready, result.Status);

        var benkyou = result.Matches.Single(m => m.Offset == 11);
        Assert.Equal(6, benkyou.Length);
        var word = benkyou.Words[0];
        Assert.Equal("勉強", word.DictionaryForm);
        Assert.Equal([InflectionReason.PolitePast], word.Inflections);
        Assert.Contains(result.Entries, e => e.Id == word.EntryId && e.Senses[0].Glosses.Contains("study"));
    }

    [Fact]
    public async Task GetInfo_GivesAttribution()
    {
        using var client = await CreateSignedInClientAsync();

        var info = await WaitUntilReadyAsync(client);

        Assert.Equal(19, info.EntryCount);
        Assert.Equal("2026-01-02", info.DataDate);
        Assert.Contains("EDRDG", info.Attribution, StringComparison.Ordinal);
        Assert.StartsWith("https://", info.AttributionUrl, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Dictionary/Japanese/Lookup")]
    [InlineData("Dictionary/Japanese/Lookup?text=")]
    public async Task Lookup_WithoutText_IsBadRequest(string url)
    {
        using var client = await CreateSignedInClientAsync();

        using var response = await client.GetAsync(new Uri(url, UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Lookup_TooLongText_IsBadRequest()
    {
        using var client = await CreateSignedInClientAsync();

        using var response = await client.GetAsync(new Uri("Dictionary/Japanese/Lookup?text=" + new string('あ', 501), UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Lookup_SignedOut_IsUnauthorized()
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync(new Uri("Dictionary/Japanese/Lookup?text=" + Uri.EscapeDataString("食べる"), UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task<DictionaryInfoDto> WaitUntilReadyAsync(HttpClient client)
    {
        // The dictionary is prepared in the background after the server starts
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var info = await client.GetFromJsonAsync<DictionaryInfoDto>("Dictionary/Japanese", JsonDefaults.Options, TestContext.Current.CancellationToken);
            Assert.NotNull(info);
            Assert.NotEqual(DictionaryStatus.Failed, info.Status);
            if (info.Status == DictionaryStatus.Ready)
            {
                return info;
            }

            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        throw new TimeoutException("The dictionary did not get ready.");
    }

    private async Task<HttpClient> CreateSignedInClientAsync()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.AddAuthHeader(_accessToken ??= await AuthHelper.CompleteStartupAsync(client));
        return client;
    }
}
