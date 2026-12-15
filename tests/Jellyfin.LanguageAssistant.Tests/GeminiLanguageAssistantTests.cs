using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Database.Implementations;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Locking;
using Jellyfin.Database.Providers.Sqlite;
using Jellyfin.LanguageAssistant.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Assistant;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Assistant;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.LanguageAssistant.Tests;

public sealed class GeminiLanguageAssistantTests : IDisposable
{
    private static readonly Guid _seriesId = Guid.NewGuid();
    private static readonly Guid _season1Id = Guid.NewGuid();
    private static readonly Guid _season2Id = Guid.NewGuid();

    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<JellyfinDbContext> _dbOptions;
    private readonly FakeChatClient _chat = new();
    private readonly AssistantOptions _options = new() { ApiKey = "test-key" };
    private readonly Dictionary<Guid, BaseItem> _items = [];
    private readonly GeminiLanguageAssistant _assistant;
    private readonly Guid _userId;
    private readonly Guid _otherUserId;

    private readonly Episode _s1e1;
    private readonly Episode _s1e2;
    private readonly Episode _s2e1;
    private readonly Movie _movie;

    public GeminiLanguageAssistantTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _dbOptions = new DbContextOptionsBuilder<JellyfinDbContext>().UseSqlite(_connection).Options;

        _s1e1 = AddEpisode("First Day", _season1Id, 1, 1);
        _s1e2 = AddEpisode("Second Day", _season1Id, 1, 2);
        _s2e1 = AddEpisode("New Term", _season2Id, 2, 1);
        _movie = new Movie { Id = Guid.NewGuid(), Name = "A Film", ProductionYear = 1999 };
        _items[_movie.Id] = _movie;

        using (var context = CreateDbContext())
        {
            context.Database.EnsureCreated();
            var user = new User("admin", "auth", "reset") { Id = Guid.NewGuid() };
            var other = new User("other", "auth", "reset") { Id = Guid.NewGuid() };
            context.Users.AddRange(user, other);
            context.BaseItems.AddRange(_items.Keys.Select(id => new BaseItemEntity { Id = id, Type = "MediaBrowser.Controller.Entities.TV.Episode" }));
            context.SaveChanges();
            _userId = user.Id;
            _otherUserId = other.Id;
        }

        var factory = new Mock<IDbContextFactory<JellyfinDbContext>>();
        factory.Setup(f => f.CreateDbContext()).Returns(CreateDbContext);

        var configuration = new Mock<IConfigurationManager>();
        configuration.Setup(c => c.GetConfiguration(AssistantConfigurationFactory.Key)).Returns(() => _options);

        var library = new Mock<ILibraryManager>();
        library.Setup(l => l.GetItemById(It.IsAny<Guid>())).Returns((Guid id) => _items.GetValueOrDefault(id));

        _assistant = new GeminiLanguageAssistant(
            configuration.Object,
            library.Object,
            _chat,
            factory.Object,
            TimeProvider.System,
            NullLogger<GeminiLanguageAssistant>.Instance);
        _assistant.RetryDelays = [TimeSpan.Zero, TimeSpan.Zero];
    }

    public void Dispose()
    {
        _chat.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task SendMessage_TellsTheModelTheEpisodeAndTheLine_AndSavesBothMessages()
    {
        var reply = await _assistant.SendMessageAsync(_userId, _s1e2, Question("What does 行くぞ mean?"), CancellationToken.None);

        var request = Assert.Single(_chat.Requests);
        Assert.Equal(ChatRole.System, request[0].Role);
        Assert.Contains("episode 2 of season 1 of the series \"Some Show\", titled \"Second Day\"", request[0].Text, StringComparison.Ordinal);
        Assert.Equal(ChatRole.User, request[1].Role);
        Assert.Contains("Subtitle line: 「行くぞ」", request[1].Text, StringComparison.Ordinal);
        Assert.Contains("「二」 / 「三」", request[1].Text, StringComparison.Ordinal);
        Assert.Contains("「四」 / 「五」", request[1].Text, StringComparison.Ordinal);
        Assert.DoesNotContain("「一」", request[1].Text, StringComparison.Ordinal);
        Assert.Equal("test-key", _chat.ApiKey);
        Assert.Equal(AssistantOptions.DefaultModel, _chat.Model);

        Assert.Equal(AssistantMessageRole.Request, reply.Request.Role);
        Assert.Equal("What does 行くぞ mean?", reply.Request.Text);
        Assert.Equal(["二", "三"], reply.Request.Line!.Before);
        Assert.Equal(AssistantMessageRole.Response, reply.Response.Role);
        Assert.Equal("An answer", reply.Response.Text);
        Assert.Equal(AssistantOptions.DefaultModel, reply.Response.Model);
        Assert.True(reply.Response.Id > reply.Request.Id);
        Assert.Equal(2, reply.Conversation.MessageCount);
        Assert.Equal(_s1e2.Id, reply.Conversation.ItemId);
        Assert.Equal("Some Show", reply.Conversation.SeriesName);
        Assert.Equal(1, reply.Conversation.SeasonNumber);
        Assert.Equal(2, reply.Conversation.EpisodeNumber);

        var saved = _assistant.GetConversation(_userId, _s1e2.Id);
        Assert.NotNull(saved);
        Assert.Equal([AssistantMessageRole.Request, AssistantMessageRole.Response], saved.Messages!.Select(m => m.Role));
        Assert.Equal("行くぞ", saved.Messages![0].Line!.Text);
        Assert.Equal(["四", "五"], saved.Messages![0].Line!.After);
        Assert.Null(saved.Messages![1].Line);
    }

    [Fact]
    public async Task SendMessage_Again_ResumesTheConversation()
    {
        await _assistant.SendMessageAsync(_userId, _s1e1, Question("First question"), CancellationToken.None);
        _chat.Answer = (_, _) => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "Second answer")));

        var reply = await _assistant.SendMessageAsync(_userId, _s1e1, new AssistantSendMessageDto { Text = "And this?" }, CancellationToken.None);

        var second = _chat.Requests[1];
        Assert.Equal([ChatRole.System, ChatRole.User, ChatRole.Assistant, ChatRole.User], second.Select(m => m.Role));
        Assert.Contains("First question", second[1].Text, StringComparison.Ordinal);
        Assert.Equal("An answer", second[2].Text);
        Assert.Equal("And this?", second[3].Text);
        Assert.Equal(4, reply.Conversation.MessageCount);
        Assert.Single(_assistant.GetConversations(_userId, new AssistantConversationQuery()).Items);
    }

    [Fact]
    public async Task SendMessage_ProviderFails_SavesNothing()
    {
        _chat.Answer = (_, _) => throw new HttpRequestException("Quota", null, HttpStatusCode.TooManyRequests);

        var error = await Assert.ThrowsAsync<AssistantException>(() => _assistant.SendMessageAsync(_userId, _s1e1, Question("Hi"), CancellationToken.None));

        Assert.Equal(AssistantErrorKind.QuotaExceeded, error.Kind);
        Assert.Null(_assistant.GetConversation(_userId, _s1e1.Id));
    }

    [Fact]
    public async Task SendMessage_NoAnswer_IsBlocked()
    {
        _chat.Answer = (_, _) => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, string.Empty)) { FinishReason = ChatFinishReason.ContentFilter });

        var error = await Assert.ThrowsAsync<AssistantException>(() => _assistant.SendMessageAsync(_userId, _s1e1, Question("Hi"), CancellationToken.None));

        Assert.Equal(AssistantErrorKind.Blocked, error.Kind);
        Assert.Null(_assistant.GetConversation(_userId, _s1e1.Id));
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, "key")]
    public async Task SendMessage_NotConfigured_DoesNotAsk(bool enabled, string? apiKey)
    {
        _options.Enabled = enabled;
        _options.ApiKey = apiKey;

        var error = await Assert.ThrowsAsync<AssistantException>(() => _assistant.SendMessageAsync(_userId, _s1e1, Question("Hi"), CancellationToken.None));

        Assert.Equal(AssistantErrorKind.NotConfigured, error.Kind);
        Assert.Empty(_chat.Requests);
    }

    [Fact]
    public async Task SendMessage_BusyModel_AsksAgainAndAnswers()
    {
        var calls = 0;
        _chat.Answer = (_, _) => ++calls < 3
            ? throw new HttpRequestException("High demand", null, HttpStatusCode.ServiceUnavailable)
            : Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "Finally")));

        var reply = await _assistant.SendMessageAsync(_userId, _s1e1, Question("Hi"), CancellationToken.None);

        Assert.Equal("Finally", reply.Response.Text);
        Assert.Equal(3, calls);
    }

    [Fact]
    public async Task SendMessage_StillBusy_GivesUpAndSavesNothing()
    {
        _chat.Answer = (_, _) => throw new HttpRequestException("High demand", null, HttpStatusCode.ServiceUnavailable);

        var error = await Assert.ThrowsAsync<AssistantException>(() => _assistant.SendMessageAsync(_userId, _s1e1, Question("Hi"), CancellationToken.None));

        Assert.Equal(AssistantErrorKind.Unavailable, error.Kind);
        Assert.Contains("busy", error.Message, StringComparison.Ordinal);
        Assert.Equal(3, _chat.Requests.Count);
        Assert.Null(_assistant.GetConversation(_userId, _s1e1.Id));
    }

    [Fact]
    public async Task SendMessage_Quota_DoesNotAskAgain()
    {
        _chat.Answer = (_, _) => throw new HttpRequestException("Quota", null, HttpStatusCode.TooManyRequests);

        await Assert.ThrowsAsync<AssistantException>(() => _assistant.SendMessageAsync(_userId, _s1e1, Question("Hi"), CancellationToken.None));

        Assert.Single(_chat.Requests);
    }

    [Fact]
    public async Task GetModels_UsesTheSavedKey()
    {
        var models = await _assistant.GetModelsAsync(CancellationToken.None);

        Assert.Equal("gemini-test", Assert.Single(models).Id);
        Assert.Equal("test-key", _chat.ApiKey);
    }

    [Fact]
    public async Task GetModels_NoKey_NotConfigured()
    {
        _options.ApiKey = null;

        var error = await Assert.ThrowsAsync<AssistantException>(() => _assistant.GetModelsAsync(CancellationToken.None));

        Assert.Equal(AssistantErrorKind.NotConfigured, error.Kind);
    }

    [Fact]
    public async Task GetModels_WrongKey_Rejected()
    {
        _chat.Models = _ => throw new HttpRequestException("API key not valid", null, HttpStatusCode.BadRequest);

        var error = await Assert.ThrowsAsync<AssistantException>(() => _assistant.GetModelsAsync(CancellationToken.None));

        Assert.Equal(AssistantErrorKind.Rejected, error.Kind);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SendMessage_EmptyQuestion_IsRefused(string text)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _assistant.SendMessageAsync(_userId, _s1e1, new AssistantSendMessageDto { Text = text }, CancellationToken.None));
        Assert.Empty(_chat.Requests);
    }

    [Fact]
    public async Task SendMessage_TooLong_IsRefused()
    {
        var question = new AssistantSendMessageDto { Text = new string('a', GeminiLanguageAssistant.MaxQuestionLength + 1) };
        await Assert.ThrowsAsync<ArgumentException>(() => _assistant.SendMessageAsync(_userId, _s1e1, question, CancellationToken.None));

        var line = new AssistantSendMessageDto { Text = "Hi", Line = new AssistantLineContextDto { Text = new string('あ', GeminiLanguageAssistant.MaxLineLength + 1) } };
        await Assert.ThrowsAsync<ArgumentException>(() => _assistant.SendMessageAsync(_userId, _s1e1, line, CancellationToken.None));

        Assert.Empty(_chat.Requests);
    }

    [Fact]
    public async Task SendMessage_NotAVideo_IsRefused()
    {
        var series = new Series { Id = _seriesId, Name = "Some Show" };

        await Assert.ThrowsAsync<ArgumentException>(() => _assistant.SendMessageAsync(_userId, series, Question("Hi"), CancellationToken.None));
    }

    [Fact]
    public async Task GetConversations_FiltersByItemSeasonAndSeries_ForTheUserOnly()
    {
        await _assistant.SendMessageAsync(_userId, _s1e1, Question("1"), CancellationToken.None);
        await _assistant.SendMessageAsync(_userId, _s1e2, Question("2"), CancellationToken.None);
        await _assistant.SendMessageAsync(_userId, _s2e1, Question("3"), CancellationToken.None);
        await _assistant.SendMessageAsync(_userId, _movie, Question("4"), CancellationToken.None);
        await _assistant.SendMessageAsync(_otherUserId, _s1e1, Question("5"), CancellationToken.None);

        Assert.Equal(4, _assistant.GetConversations(_userId, new AssistantConversationQuery()).TotalRecordCount);
        Assert.Equal(3, _assistant.GetConversations(_userId, new AssistantConversationQuery { SeriesId = _seriesId }).TotalRecordCount);
        Assert.Equal(
            new[] { _s1e2.Id, _s1e1.Id },
            _assistant.GetConversations(_userId, new AssistantConversationQuery { SeasonId = _season1Id }).Items.Select(c => c.ItemId));
        Assert.Equal(_movie.Id, Assert.Single(_assistant.GetConversations(_userId, new AssistantConversationQuery { ItemId = _movie.Id }).Items).ItemId);

        var page = _assistant.GetConversations(_userId, new AssistantConversationQuery { StartIndex = 1, Limit = 2 });
        Assert.Equal(4, page.TotalRecordCount);
        Assert.Equal(1, page.StartIndex);
        Assert.Equal(new[] { _s2e1.Id, _s1e2.Id }, page.Items.Select(c => c.ItemId));
        Assert.All(page.Items, c => Assert.Null(c.Messages));
    }

    [Fact]
    public async Task DeleteConversations_BySeason_DeletesOnlyThoseAndTheirMessages()
    {
        await _assistant.SendMessageAsync(_userId, _s1e1, Question("1"), CancellationToken.None);
        await _assistant.SendMessageAsync(_userId, _s1e2, Question("2"), CancellationToken.None);
        await _assistant.SendMessageAsync(_userId, _s2e1, Question("3"), CancellationToken.None);
        await _assistant.SendMessageAsync(_otherUserId, _s1e1, Question("4"), CancellationToken.None);

        Assert.Equal(2, _assistant.DeleteConversations(_userId, new AssistantConversationQuery { SeasonId = _season1Id }));

        Assert.Equal(_s2e1.Id, Assert.Single(_assistant.GetConversations(_userId, new AssistantConversationQuery()).Items).ItemId);
        Assert.NotNull(_assistant.GetConversation(_otherUserId, _s1e1.Id));
        using var context = CreateDbContext();
        Assert.Equal(4, context.AssistantMessages.Count());
    }

    [Fact]
    public void DeleteConversations_WithoutFilter_IsRefused()
    {
        Assert.Throws<ArgumentException>(() => _assistant.DeleteConversations(_userId, new AssistantConversationQuery()));
    }

    [Fact]
    public async Task DeleteConversation_DeletesIt()
    {
        await _assistant.SendMessageAsync(_userId, _s1e1, Question("1"), CancellationToken.None);

        Assert.True(_assistant.DeleteConversation(_userId, _s1e1.Id));
        Assert.False(_assistant.DeleteConversation(_userId, _s1e1.Id));
        Assert.Null(_assistant.GetConversation(_userId, _s1e1.Id));
    }

    [Fact]
    public async Task DeleteMessage_DeletesOnlyThatMessage_OfThatUser()
    {
        var reply = await _assistant.SendMessageAsync(_userId, _s1e1, Question("1"), CancellationToken.None);

        Assert.False(_assistant.DeleteMessage(_otherUserId, _s1e1.Id, reply.Response.Id));
        Assert.False(_assistant.DeleteMessage(_userId, _s1e2.Id, reply.Response.Id));
        Assert.True(_assistant.DeleteMessage(_userId, _s1e1.Id, reply.Response.Id));

        var message = Assert.Single(_assistant.GetConversation(_userId, _s1e1.Id)!.Messages!);
        Assert.Equal(reply.Request.Id, message.Id);
    }

    [Fact]
    public void CreateConversation_StartsItOnce_AndCanBeRenamed()
    {
        var (created, isNew) = _assistant.CreateConversation(_userId, _s1e1, " Vocabulary ");
        var (again, isNewAgain) = _assistant.CreateConversation(_userId, _s1e1, null);

        Assert.True(isNew);
        Assert.False(isNewAgain);
        Assert.Equal(created.Id, again.Id);
        Assert.Equal("Vocabulary", again.Title);
        Assert.Equal(0, again.MessageCount);
        Assert.Equal(_seriesId, again.SeriesId);

        var renamed = _assistant.UpdateConversation(_userId, _s1e1.Id, new AssistantConversationUpdateDto { Title = string.Empty });
        Assert.NotNull(renamed);
        Assert.Null(renamed.Title);
        Assert.Null(_assistant.UpdateConversation(_userId, _s1e2.Id, new AssistantConversationUpdateDto { Title = "x" }));
    }

    [Fact]
    public void UpdateSettings_KeepsWhatIsNotSent_AndNeverGivesTheKey()
    {
        var configuration = new Mock<IConfigurationManager>();
        var options = new AssistantOptions();
        configuration.Setup(c => c.GetConfiguration(AssistantConfigurationFactory.Key)).Returns(() => options);
        configuration.Setup(c => c.SaveConfiguration(AssistantConfigurationFactory.Key, It.IsAny<object>()))
            .Callback((string _, object saved) => options = (AssistantOptions)saved);
        var assistant = new GeminiLanguageAssistant(configuration.Object, Mock.Of<ILibraryManager>(), _chat, Mock.Of<IDbContextFactory<JellyfinDbContext>>(), TimeProvider.System, NullLogger<GeminiLanguageAssistant>.Instance);

        Assert.False(assistant.GetSettings().IsAvailable);

        var settings = assistant.UpdateSettings(new AssistantSettingsUpdateDto { ApiKey = " secret " });
        Assert.True(settings.HasApiKey);
        Assert.True(settings.IsAvailable);
        Assert.Equal(AssistantOptions.DefaultModel, settings.Model);
        Assert.Equal("secret", options.ApiKey);

        settings = assistant.UpdateSettings(new AssistantSettingsUpdateDto { Model = "gemini-2.5-pro", Enabled = false });
        Assert.Equal("gemini-2.5-pro", settings.Model);
        Assert.False(settings.IsAvailable);
        Assert.Equal("secret", options.ApiKey);

        settings = assistant.UpdateSettings(new AssistantSettingsUpdateDto { ApiKey = string.Empty, Model = " " });
        Assert.False(settings.HasApiKey);
        Assert.Equal(AssistantOptions.DefaultModel, settings.Model);
    }

    private static AssistantSendMessageDto Question(string text) => new()
    {
        Text = text,
        Line = new AssistantLineContextDto { Text = "行くぞ", Before = ["一", "二", "三"], After = ["四", "五", "六"] }
    };

    private Episode AddEpisode(string name, Guid seasonId, int season, int episode)
    {
        var item = new Episode
        {
            Id = Guid.NewGuid(),
            Name = name,
            SeriesName = "Some Show",
            SeriesId = _seriesId,
            SeasonId = seasonId,
            ParentIndexNumber = season,
            IndexNumber = episode
        };
        _items[item.Id] = item;
        return item;
    }

    private JellyfinDbContext CreateDbContext() => new(
        _dbOptions,
        NullLogger<JellyfinDbContext>.Instance,
        new SqliteDatabaseProvider(Mock.Of<IApplicationPaths>(), NullLogger<SqliteDatabaseProvider>.Instance),
        new NoLockBehavior(NullLogger<NoLockBehavior>.Instance));
}
