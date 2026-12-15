using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Jellyfin.Api.Models.UserDtos;
using Jellyfin.Extensions.Json;
using MediaBrowser.Model.Assistant;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Querying;
using Xunit;

namespace Jellyfin.Server.Integration.Tests.Controllers;

public sealed class AssistantControllerTests : IClassFixture<JellyfinApplicationFactory>
{
    private static string? _accessToken;

    private readonly JellyfinApplicationFactory _factory;

    public AssistantControllerTests(JellyfinApplicationFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData("Assistant/Settings")]
    [InlineData("Assistant/Conversations")]
    public async Task SignedOut_Unauthorized(string url)
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync(new Uri(url, UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task NonAdmin_Forbidden()
    {
        using var client = await CreateSignedInClientAsync();
        const string Name = "assistant-tests-user";
        const string Password = "assistant-tests-password";
        using (var created = await client.PostAsJsonAsync("Users/New", new CreateUserByName { Name = Name, Password = Password }, JsonDefaults.Options, TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        }

        using var userClient = _factory.CreateClient();
        using var login = new HttpRequestMessage(HttpMethod.Post, "Users/AuthenticateByName");
        login.Headers.TryAddWithoutValidation(AuthHelper.AuthHeaderName, AuthHelper.DummyAuthHeader);
        login.Content = JsonContent.Create(new AuthenticateUserByName { Username = Name, Pw = Password }, options: JsonDefaults.Options);
        using var loginResponse = await userClient.SendAsync(login, TestContext.Current.CancellationToken);
        loginResponse.EnsureSuccessStatusCode();
        using var auth = await JsonDocument.ParseAsync(await loginResponse.Content.ReadAsStreamAsync(TestContext.Current.CancellationToken), cancellationToken: TestContext.Current.CancellationToken);
        userClient.DefaultRequestHeaders.AddAuthHeader(auth.RootElement.GetProperty("AccessToken").GetString()!);

        using var settings = await userClient.GetAsync(new Uri("Assistant/Settings", UriKind.Relative), TestContext.Current.CancellationToken);
        using var conversations = await userClient.GetAsync(new Uri("Assistant/Conversations", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, settings.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, conversations.StatusCode);
    }

    [Fact]
    public async Task Settings_SaveKeyWithoutRevealingIt()
    {
        using var client = await CreateSignedInClientAsync();
        const string Key = "test-only-key-not-real";

        var initial = await client.GetFromJsonAsync<AssistantSettingsDto>("Assistant/Settings", JsonDefaults.Options, TestContext.Current.CancellationToken);
        Assert.NotNull(initial);
        Assert.Equal("gemini-flash-latest", initial.Model);
        Assert.False(initial.HasApiKey);
        Assert.False(initial.IsAvailable);

        using (var saved = await client.PostAsJsonAsync("Assistant/Settings", new AssistantSettingsUpdateDto { ApiKey = Key, Model = "gemini-test" }, JsonDefaults.Options, TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
            var body = await saved.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.DoesNotContain(Key, body, StringComparison.Ordinal);
            var dto = await saved.Content.ReadFromJsonAsync<AssistantSettingsDto>(JsonDefaults.Options, TestContext.Current.CancellationToken);
            Assert.True(dto!.HasApiKey);
            Assert.True(dto.IsAvailable);
            Assert.Equal("gemini-test", dto.Model);
        }

        using (var cleared = await client.PostAsJsonAsync("Assistant/Settings", new AssistantSettingsUpdateDto { ApiKey = string.Empty, Model = string.Empty }, JsonDefaults.Options, TestContext.Current.CancellationToken))
        {
            var dto = await cleared.Content.ReadFromJsonAsync<AssistantSettingsDto>(JsonDefaults.Options, TestContext.Current.CancellationToken);
            Assert.False(dto!.HasApiKey);
            Assert.Equal("gemini-flash-latest", dto.Model);
        }
    }

    [Fact]
    public async Task GetModels_NoKey_ServiceUnavailable()
    {
        using var client = await CreateSignedInClientAsync();

        using var response = await client.GetAsync(new Uri("Assistant/Models", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task GetConversations_EmptyAtFirst()
    {
        using var client = await CreateSignedInClientAsync();

        var result = await client.GetFromJsonAsync<QueryResult<AssistantConversationDto>>("Assistant/Conversations?seriesId=" + Guid.NewGuid(), JsonDefaults.Options, TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.Empty(result.Items);
        Assert.Equal(0, result.TotalRecordCount);
    }

    [Fact]
    public async Task UnknownItem_NotFound()
    {
        using var client = await CreateSignedInClientAsync();
        var url = "Assistant/Conversations/" + Guid.NewGuid().ToString("N");

        using var get = await client.GetAsync(new Uri(url, UriKind.Relative), TestContext.Current.CancellationToken);
        using var create = await client.PostAsync(new Uri(url, UriKind.Relative), null, TestContext.Current.CancellationToken);
        using var send = await client.PostAsJsonAsync(url + "/Messages", new AssistantSendMessageDto { Text = "What does this mean?" }, JsonDefaults.Options, TestContext.Current.CancellationToken);
        using var delete = await client.DeleteAsync(new Uri(url, UriKind.Relative), TestContext.Current.CancellationToken);
        using var deleteMessage = await client.DeleteAsync(new Uri(url + "/Messages/1", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, create.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, send.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, deleteMessage.StatusCode);
    }

    [Fact]
    public async Task SendMessage_NotAVideo_BadRequest()
    {
        using var client = await CreateSignedInClientAsync();
        var root = await AuthHelper.GetRootFolderDtoAsync(client);

        using var response = await client.PostAsJsonAsync("Assistant/Conversations/" + root.Id.ToString("N") + "/Messages", new AssistantSendMessageDto { Text = "Hello" }, JsonDefaults.Options, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task DeleteConversations_NeedsAFilter()
    {
        using var client = await CreateSignedInClientAsync();

        using var noFilter = await client.DeleteAsync(new Uri("Assistant/Conversations", UriKind.Relative), TestContext.Current.CancellationToken);
        using var bySeries = await client.DeleteAsync(new Uri("Assistant/Conversations?seriesId=" + Guid.NewGuid(), UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, noFilter.StatusCode);
        Assert.Equal(HttpStatusCode.OK, bySeries.StatusCode);
        var result = await bySeries.Content.ReadFromJsonAsync<AssistantDeleteResultDto>(JsonDefaults.Options, TestContext.Current.CancellationToken);
        Assert.Equal(0, result!.DeletedCount);
    }

    private async Task<HttpClient> CreateSignedInClientAsync()
    {
        var client = _factory.CreateClient();
        _accessToken ??= await AuthHelper.CompleteStartupAsync(client);
        client.DefaultRequestHeaders.AddAuthHeader(_accessToken);
        return client;
    }
}
