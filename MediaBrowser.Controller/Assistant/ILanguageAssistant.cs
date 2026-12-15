using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Model.Assistant;
using MediaBrowser.Model.Querying;

namespace MediaBrowser.Controller.Assistant;

/// <summary>
/// The language assistant: a large language model that answers questions about what is said in a video, such as a
/// subtitle line's translation. Each user has one conversation per item, which is saved, so it can be picked up
/// again later.
/// </summary>
public interface ILanguageAssistant
{
    /// <summary>
    /// Gets the settings, without the API key.
    /// </summary>
    /// <returns>The settings.</returns>
    AssistantSettingsDto GetSettings();

    /// <summary>
    /// Changes the settings.
    /// </summary>
    /// <param name="update">The changes.</param>
    /// <returns>The settings, as they are now.</returns>
    AssistantSettingsDto UpdateSettings(AssistantSettingsUpdateDto update);

    /// <summary>
    /// Lists the Gemini models the saved API key can chat with.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The models.</returns>
    /// <exception cref="AssistantException">There is no API key, or Gemini could not be asked.</exception>
    Task<IReadOnlyList<AssistantModelDto>> GetModelsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Lists a user's conversations, the most recently changed first, without their messages.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="query">Which conversations.</param>
    /// <returns>The conversations.</returns>
    QueryResult<AssistantConversationDto> GetConversations(Guid userId, AssistantConversationQuery query);

    /// <summary>
    /// Gets a user's conversation about an item, with its messages.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="itemId">The item.</param>
    /// <returns>The conversation, or <c>null</c> when there is none.</returns>
    AssistantConversationDto? GetConversation(Guid userId, Guid itemId);

    /// <summary>
    /// Starts a user's conversation about an item, or gets the one already there.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="item">The item, which has to be a video.</param>
    /// <param name="title">A name for the conversation, if any.</param>
    /// <returns>The conversation, and whether it is new.</returns>
    (AssistantConversationDto Conversation, bool IsNew) CreateConversation(Guid userId, BaseItem item, string? title);

    /// <summary>
    /// Changes a user's conversation about an item.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="update">The changes.</param>
    /// <returns>The conversation, or <c>null</c> when there is none.</returns>
    AssistantConversationDto? UpdateConversation(Guid userId, Guid itemId, AssistantConversationUpdateDto update);

    /// <summary>
    /// Deletes a user's conversation about an item, with its messages.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="itemId">The item.</param>
    /// <returns>Whether there was one.</returns>
    bool DeleteConversation(Guid userId, Guid itemId);

    /// <summary>
    /// Deletes a user's conversations about the episodes of a season or a series.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="query">Which conversations. At least one filter has to be set.</param>
    /// <returns>How many were deleted.</returns>
    int DeleteConversations(Guid userId, AssistantConversationQuery query);

    /// <summary>
    /// Deletes a message of a user's conversation about an item.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="messageId">The message.</param>
    /// <returns>Whether there was one.</returns>
    bool DeleteMessage(Guid userId, Guid itemId, long messageId);

    /// <summary>
    /// Asks the assistant a question in a user's conversation about an item, which is started when there is none.
    /// The question and the answer are saved together, once the answer has come.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="item">The item, which has to be a video.</param>
    /// <param name="message">The question.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The question and the answer.</returns>
    /// <exception cref="AssistantException">The assistant could not answer.</exception>
    Task<AssistantReplyDto> SendMessageAsync(Guid userId, BaseItem item, AssistantSendMessageDto message, CancellationToken cancellationToken);
}
