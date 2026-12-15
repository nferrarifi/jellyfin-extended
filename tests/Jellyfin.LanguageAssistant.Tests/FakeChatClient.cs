using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Model.Assistant;
using Microsoft.Extensions.AI;

namespace Jellyfin.LanguageAssistant.Tests;

/// <summary>
/// Answers in place of Gemini, and keeps what it was asked.
/// </summary>
internal sealed class FakeChatClient : IChatClient, IAssistantChatClientFactory
{
    public List<List<ChatMessage>> Requests { get; } = [];

    public string? ApiKey { get; private set; }

    public string? Model { get; private set; }

    /// <summary>
    /// Gets or sets what to answer, or the error to throw.
    /// </summary>
    public Func<IReadOnlyList<ChatMessage>, CancellationToken, Task<ChatResponse>> Answer { get; set; }
        = (_, _) => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "An answer")));

    /// <summary>
    /// Gets or sets the models to list, or the error to throw.
    /// </summary>
    public Func<string, Task<IReadOnlyList<AssistantModelDto>>> Models { get; set; }
        = _ => Task.FromResult<IReadOnlyList<AssistantModelDto>>([new AssistantModelDto { Id = "gemini-test", DisplayName = "Gemini Test" }]);

    public Task<IReadOnlyList<AssistantModelDto>> ListModelsAsync(string apiKey, CancellationToken cancellationToken)
    {
        ApiKey = apiKey;
        return Models(apiKey);
    }

    public IChatClient GetChatClient(string apiKey, string model)
    {
        ApiKey = apiKey;
        Model = model;
        return this;
    }

    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var list = messages.ToList();
        Requests.Add(list);
        return await Answer(list, cancellationToken).ConfigureAwait(false);
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var response = await GetResponseAsync(messages, options, cancellationToken).ConfigureAwait(false);
        foreach (var update in response.ToChatResponseUpdates())
        {
            yield return update;
        }
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}
