using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Google.GenAI;
using Google.GenAI.Types;
using MediaBrowser.Model.Assistant;
using Microsoft.Extensions.AI;

namespace Jellyfin.LanguageAssistant;

/// <summary>
/// Gives chat clients for Google's Gemini API. One client is kept, and made again when the API key or the model
/// changes, so its connections are reused.
/// </summary>
public sealed class GeminiChatClientFactory : IAssistantChatClientFactory, IDisposable
{
    /// <summary>
    /// The version of Gemini's API to use. The models that keep up to date, such as <c>gemini-flash-latest</c>,
    /// and the newest ones are only served by the beta version; the stable one does not find them.
    /// </summary>
    internal const string ApiVersion = "v1beta";

    private readonly object _lock = new();
    private Client? _client;
    private IChatClient? _chatClient;
    private string? _apiKey;
    private string? _model;

    /// <inheritdoc />
    public IChatClient GetChatClient(string apiKey, string model)
    {
        ArgumentException.ThrowIfNullOrEmpty(apiKey);
        ArgumentException.ThrowIfNullOrEmpty(model);

        lock (_lock)
        {
            if (_chatClient is null || !string.Equals(apiKey, _apiKey, StringComparison.Ordinal) || !string.Equals(model, _model, StringComparison.Ordinal))
            {
                // A request still using the old client keeps working: it is only let go, not disposed
                _client = CreateClient(apiKey);
                _chatClient = _client.AsIChatClient(model);
                _apiKey = apiKey;
                _model = model;
            }

            return _chatClient;
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AssistantModelDto>> ListModelsAsync(string apiKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(apiKey);

        using var client = CreateClient(apiKey);
        // Google's own models: without QueryBase, the library lists the key's tuned models instead, usually none
        var pager = await client.Models.ListAsync(new ListModelsConfig { PageSize = 100, QueryBase = true }, cancellationToken).ConfigureAwait(false);
        var models = new List<Model>();
        await foreach (var model in pager.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            models.Add(model);
        }

        return GeminiModels.ToChatModels(models);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_lock)
        {
            _chatClient?.Dispose();
            _client?.Dispose();
            _chatClient = null;
            _client = null;
        }
    }

    private static Client CreateClient(string apiKey)
        => new(apiKey: apiKey, httpOptions: new HttpOptions { ApiVersion = ApiVersion });
}
