using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.LanguageAssistant.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Assistant;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Assistant;
using MediaBrowser.Model.Querying;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using DbRole = Jellyfin.Database.Implementations.Enums.AssistantMessageRole;

namespace Jellyfin.LanguageAssistant;

/// <summary>
/// The language assistant, answering with Google's Gemini models. See <see cref="ILanguageAssistant"/>.
/// </summary>
public class GeminiLanguageAssistant : ILanguageAssistant
{
    /// <summary>
    /// The longest question that can be asked, in characters.
    /// </summary>
    public const int MaxQuestionLength = 4000;

    /// <summary>
    /// The longest subtitle line that can be sent, in characters.
    /// </summary>
    public const int MaxLineLength = 500;

    /// <summary>
    /// The longest conversation name, in characters.
    /// </summary>
    public const int MaxTitleLength = 200;

    /// <summary>
    /// The longest answer that is asked for, in tokens.
    /// </summary>
    private const int MaxAnswerTokens = 2048;

    private static readonly TimeSpan _answerTimeout = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan _modelsTimeout = TimeSpan.FromSeconds(20);

    private readonly IConfigurationManager _configurationManager;
    private readonly ILibraryManager _libraryManager;
    private readonly IAssistantChatClientFactory _chatClientFactory;
    private readonly AssistantConversationStore _store;
    private readonly ILogger<GeminiLanguageAssistant> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="GeminiLanguageAssistant"/> class.
    /// </summary>
    /// <param name="configurationManager">The configuration manager.</param>
    /// <param name="libraryManager">The library manager.</param>
    /// <param name="chatClientFactory">Gives the chat client that answers.</param>
    /// <param name="dbProvider">The database context factory.</param>
    /// <param name="timeProvider">The clock.</param>
    /// <param name="logger">The logger.</param>
    public GeminiLanguageAssistant(
        IConfigurationManager configurationManager,
        ILibraryManager libraryManager,
        IAssistantChatClientFactory chatClientFactory,
        Microsoft.EntityFrameworkCore.IDbContextFactory<Jellyfin.Database.Implementations.JellyfinDbContext> dbProvider,
        TimeProvider timeProvider,
        ILogger<GeminiLanguageAssistant> logger)
    {
        _configurationManager = configurationManager;
        _libraryManager = libraryManager;
        _chatClientFactory = chatClientFactory;
        _store = new AssistantConversationStore(dbProvider, timeProvider);
        _logger = logger;
    }

    /// <summary>
    /// Gets or sets how long to wait before each time a question is asked again, when Gemini fails for a while,
    /// such as when the model is in high demand.
    /// </summary>
    internal IReadOnlyList<TimeSpan> RetryDelays { get; set; } = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5)];

    /// <inheritdoc />
    public AssistantSettingsDto GetSettings() => ToDto(GetOptions());

    /// <inheritdoc />
    public AssistantSettingsDto UpdateSettings(AssistantSettingsUpdateDto update)
    {
        ArgumentNullException.ThrowIfNull(update);

        var options = GetOptions();
        if (update.Enabled is bool enabled)
        {
            options.Enabled = enabled;
        }

        if (update.Model is not null)
        {
            options.Model = string.IsNullOrWhiteSpace(update.Model) ? AssistantOptions.DefaultModel : update.Model.Trim();
        }

        if (update.ApiKey is not null)
        {
            options.ApiKey = string.IsNullOrWhiteSpace(update.ApiKey) ? null : update.ApiKey.Trim();
        }

        _configurationManager.SaveConfiguration(AssistantConfigurationFactory.Key, options);
        return ToDto(options);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AssistantModelDto>> GetModelsAsync(CancellationToken cancellationToken)
    {
        var options = GetOptions();
        if (string.IsNullOrEmpty(options.ApiKey))
        {
            throw new AssistantException(AssistantErrorKind.NotConfigured, "Save an API key to see the models it can use.");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_modelsTimeout);
        try
        {
            var models = await _chatClientFactory.ListModelsAsync(options.ApiKey, timeout.Token).ConfigureAwait(false);
            _logger.LogDebug("Gemini listed {Count} models the language assistant can use", models.Count);
            return models;
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AssistantException(AssistantErrorKind.Unavailable, "Gemini took too long to list its models. Try again.", ex);
        }
        catch (HttpRequestException ex)
        {
            var error = AssistantErrors.FromProvider(ex, AssistantErrors.GetStatusCode(ex));
            _logger.LogWarning(ex, "The language assistant could not list Gemini's models ({Kind})", error.Kind);
            throw error;
        }
    }

    /// <inheritdoc />
    public QueryResult<AssistantConversationDto> GetConversations(Guid userId, AssistantConversationQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        var (items, total) = _store.List(userId, query);
        return new QueryResult<AssistantConversationDto>(
            query.StartIndex,
            total,
            items.Select(i => ToDto(i.Conversation, i.MessageCount, null)).ToList());
    }

    /// <inheritdoc />
    public AssistantConversationDto? GetConversation(Guid userId, Guid itemId)
    {
        var conversation = _store.Get(userId, itemId);
        return conversation is null ?
            null :
            ToDto(conversation, conversation.Messages.Count, conversation.Messages.Select(ToDto).ToList());
    }

    /// <inheritdoc />
    public (AssistantConversationDto Conversation, bool IsNew) CreateConversation(Guid userId, BaseItem item, string? title)
    {
        CheckItem(item);
        CheckTitle(title);

        var (conversation, messageCount, isNew) = _store.GetOrCreate(userId, AssistantItemInfo.From(item), title);
        return (ToDto(conversation, messageCount, null), isNew);
    }

    /// <inheritdoc />
    public AssistantConversationDto? UpdateConversation(Guid userId, Guid itemId, AssistantConversationUpdateDto update)
    {
        ArgumentNullException.ThrowIfNull(update);
        CheckTitle(update.Title);

        var updated = _store.SetTitle(userId, itemId, update.Title);
        return updated is { } u ? ToDto(u.Conversation, u.MessageCount, null) : null;
    }

    /// <inheritdoc />
    public bool DeleteConversation(Guid userId, Guid itemId)
        => _store.Delete(userId, new AssistantConversationQuery { ItemId = itemId }) > 0;

    /// <inheritdoc />
    public int DeleteConversations(Guid userId, AssistantConversationQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.ItemId is null && query.SeasonId is null && query.SeriesId is null)
        {
            throw new ArgumentException("Say which conversations to delete: an item, a season or a series.", nameof(query));
        }

        return _store.Delete(userId, query);
    }

    /// <inheritdoc />
    public bool DeleteMessage(Guid userId, Guid itemId, long messageId)
        => _store.DeleteMessage(userId, itemId, messageId);

    /// <inheritdoc />
    public async Task<AssistantReplyDto> SendMessageAsync(Guid userId, BaseItem item, AssistantSendMessageDto message, CancellationToken cancellationToken)
    {
        CheckItem(item);
        ArgumentNullException.ThrowIfNull(message);

        var text = message.Text?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            throw new ArgumentException("The question is empty.", nameof(message));
        }

        if (text.Length > MaxQuestionLength)
        {
            throw new ArgumentException($"The question is longer than {MaxQuestionLength} characters.", nameof(message));
        }

        var line = AssistantPrompt.TrimLine(message.Line);
        if (line is not null && line.Before.Append(line.Text).Concat(line.After).Any(l => l.Length > MaxLineLength))
        {
            throw new ArgumentException($"A subtitle line is longer than {MaxLineLength} characters.", nameof(message));
        }

        var options = GetOptions();
        if (!options.Enabled || string.IsNullOrEmpty(options.ApiKey))
        {
            throw new AssistantException(
                AssistantErrorKind.NotConfigured,
                options.Enabled ? "The assistant has no Gemini API key. Add one in its settings." : "The assistant is turned off in its settings.");
        }

        var info = AssistantItemInfo.From(item);
        var history = _store.GetLatestMessages(userId, info.ItemId, AssistantPrompt.MaxHistoryMessages)
            .Select(m => AssistantPrompt.ToHistory(m, ToLine(m)));
        var messages = AssistantPrompt.BuildMessages(AssistantPrompt.BuildInstructions(info), history, AssistantPrompt.FormatQuestion(text, line));

        var answer = await AskAsync(options, messages, cancellationToken).ConfigureAwait(false);

        var request = new AssistantMessage
        {
            Text = text,
            LineText = line?.Text,
            LinesBefore = line is null ? null : JsonSerializer.Serialize(line.Before),
            LinesAfter = line is null ? null : JsonSerializer.Serialize(line.After)
        };
        var response = new AssistantMessage { Text = answer, Model = options.Model };
        var (conversation, messageCount) = _store.AddTurn(userId, info, request, response);

        return new AssistantReplyDto
        {
            Conversation = ToDto(conversation, messageCount, null),
            Request = ToDto(request),
            Response = ToDto(response)
        };
    }

    private static void CheckItem(BaseItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item is not Video)
        {
            throw new ArgumentException("Conversations are about videos, such as episodes and movies.", nameof(item));
        }
    }

    private static void CheckTitle(string? title)
    {
        if (title is not null && title.Trim().Length > MaxTitleLength)
        {
            throw new ArgumentException($"The name is longer than {MaxTitleLength} characters.", nameof(title));
        }
    }

    private static AssistantSettingsDto ToDto(AssistantOptions options) => new()
    {
        Enabled = options.Enabled,
        Model = string.IsNullOrWhiteSpace(options.Model) ? AssistantOptions.DefaultModel : options.Model,
        HasApiKey = !string.IsNullOrEmpty(options.ApiKey),
        IsAvailable = options.Enabled && !string.IsNullOrEmpty(options.ApiKey)
    };

    private static AssistantMessageDto ToDto(AssistantMessage message) => new()
    {
        Id = message.Id,
        Role = message.Role == DbRole.Request ? AssistantMessageRole.Request : AssistantMessageRole.Response,
        Text = message.Text,
        Line = ToLine(message),
        Model = message.Model,
        DateCreated = DateTime.SpecifyKind(message.DateCreated, DateTimeKind.Utc)
    };

    private static AssistantLineContextDto? ToLine(AssistantMessage message)
    {
        if (message.LineText is null)
        {
            return null;
        }

        return new AssistantLineContextDto
        {
            Text = message.LineText,
            Before = ReadLines(message.LinesBefore),
            After = ReadLines(message.LinesAfter)
        };
    }

    private static string[] ReadLines(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<string[]>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private AssistantOptions GetOptions() => _configurationManager.GetConfiguration<AssistantOptions>(AssistantConfigurationFactory.Key);

    private async Task<string> AskAsync(AssistantOptions options, List<ChatMessage> messages, CancellationToken cancellationToken)
    {
        var model = string.IsNullOrWhiteSpace(options.Model) ? AssistantOptions.DefaultModel : options.Model;
        var chatClient = _chatClientFactory.GetChatClient(options.ApiKey!, model);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_answerTimeout);

        ChatResponse response;
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                response = await chatClient.GetResponseAsync(messages, new ChatOptions { MaxOutputTokens = MaxAnswerTokens }, timeout.Token).ConfigureAwait(false);
                break;
            }
            catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                throw new AssistantException(AssistantErrorKind.Unavailable, "Gemini took too long to answer. Try again.", ex);
            }
            catch (HttpRequestException ex)
            {
                var status = AssistantErrors.GetStatusCode(ex);

                // A busy model often answers a moment later, so it is asked again a few times before giving up
                if (AssistantErrors.IsTemporary(status) && attempt < RetryDelays.Count)
                {
                    _logger.LogInformation("Gemini could not answer ({Status}), asking again in {Delay}", status, RetryDelays[attempt]);
                    try
                    {
                        await Task.Delay(RetryDelays[attempt], timeout.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException delayEx) when (!cancellationToken.IsCancellationRequested)
                    {
                        throw new AssistantException(AssistantErrorKind.Unavailable, "Gemini took too long to answer. Try again.", delayEx);
                    }

                    continue;
                }

                var error = AssistantErrors.FromProvider(ex, status);
                _logger.LogWarning(ex, "The language assistant could not get an answer from Gemini ({Kind})", error.Kind);
                throw error;
            }
        }

        var answer = response.Text?.Trim();
        if (response.FinishReason == ChatFinishReason.ContentFilter || string.IsNullOrEmpty(answer))
        {
            throw new AssistantException(AssistantErrorKind.Blocked, "Gemini gave no answer to this question, which can happen when it considers it unsafe. Try asking it another way.");
        }

        return answer;
    }

    private AssistantConversationDto ToDto(AssistantConversation conversation, int messageCount, IReadOnlyList<AssistantMessageDto>? messages)
    {
        var item = _libraryManager.GetItemById(conversation.ItemId);
        var episode = item as Episode;
        return new AssistantConversationDto
        {
            Id = conversation.Id,
            ItemId = conversation.ItemId,
            ItemName = item?.Name,
            SeriesId = conversation.SeriesId,
            SeriesName = episode?.SeriesName,
            SeasonId = conversation.SeasonId,
            SeasonNumber = episode?.ParentIndexNumber,
            EpisodeNumber = episode?.IndexNumber,
            Title = conversation.Title,
            DateCreated = DateTime.SpecifyKind(conversation.DateCreated, DateTimeKind.Utc),
            DateModified = DateTime.SpecifyKind(conversation.DateModified, DateTimeKind.Utc),
            MessageCount = messageCount,
            Messages = messages
        };
    }
}
