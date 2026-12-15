using System;

namespace MediaBrowser.Model.Assistant;

/// <summary>
/// A message of a conversation with the language assistant.
/// </summary>
public class AssistantMessageDto
{
    /// <summary>
    /// Gets or sets the id. Messages are in the order of their ids.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets or sets who wrote it.
    /// </summary>
    public AssistantMessageRole Role { get; set; }

    /// <summary>
    /// Gets or sets the text: the question as the user wrote it, or the answer.
    /// </summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the subtitle line a question is about, if any.
    /// </summary>
    public AssistantLineContextDto? Line { get; set; }

    /// <summary>
    /// Gets or sets the model that wrote an answer.
    /// </summary>
    public string? Model { get; set; }

    /// <summary>
    /// Gets or sets when it was written.
    /// </summary>
    public DateTime DateCreated { get; set; }
}
