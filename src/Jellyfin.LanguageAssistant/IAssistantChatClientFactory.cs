using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Model.Assistant;
using Microsoft.Extensions.AI;

namespace Jellyfin.LanguageAssistant;

/// <summary>
/// Gets the chat client that answers the assistant's questions, so tests can give their own.
/// </summary>
public interface IAssistantChatClientFactory
{
    /// <summary>
    /// Gets a chat client for an API key and a model. It belongs to the factory, which disposes it.
    /// </summary>
    /// <param name="apiKey">The API key.</param>
    /// <param name="model">The model.</param>
    /// <returns>The chat client.</returns>
    IChatClient GetChatClient(string apiKey, string model);

    /// <summary>
    /// Lists the models an API key can chat with.
    /// </summary>
    /// <param name="apiKey">The API key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The models.</returns>
    Task<IReadOnlyList<AssistantModelDto>> ListModelsAsync(string apiKey, CancellationToken cancellationToken);
}
