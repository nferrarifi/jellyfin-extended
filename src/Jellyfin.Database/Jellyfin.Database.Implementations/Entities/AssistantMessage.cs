using System;
using Jellyfin.Database.Implementations.Enums;

namespace Jellyfin.Database.Implementations.Entities;

/// <summary>
/// A message of a conversation with the language assistant: a question, or the answer to one.
/// </summary>
public class AssistantMessage
{
    /// <summary>
    /// Gets or Sets the id, which also gives the messages' order.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets or Sets the id of the conversation.
    /// </summary>
    public Guid ConversationId { get; set; }

    /// <summary>
    /// Gets or Sets the conversation.
    /// </summary>
    public AssistantConversation? Conversation { get; set; }

    /// <summary>
    /// Gets or Sets who wrote the message.
    /// </summary>
    public AssistantMessageRole Role { get; set; }

    /// <summary>
    /// Gets or Sets the text.
    /// </summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// Gets or Sets the subtitle line a question is about, if any.
    /// </summary>
    public string? LineText { get; set; }

    /// <summary>
    /// Gets or Sets the lines before it, as a JSON array.
    /// </summary>
    public string? LinesBefore { get; set; }

    /// <summary>
    /// Gets or Sets the lines after it, as a JSON array.
    /// </summary>
    public string? LinesAfter { get; set; }

    /// <summary>
    /// Gets or Sets the model that wrote an answer.
    /// </summary>
    public string? Model { get; set; }

    /// <summary>
    /// Gets or Sets when the message was written.
    /// </summary>
    public DateTime DateCreated { get; set; }
}
