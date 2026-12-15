namespace MediaBrowser.Model.Assistant;

/// <summary>
/// A question and the language assistant's answer, as they were saved.
/// </summary>
public class AssistantReplyDto
{
    /// <summary>
    /// Gets or sets the conversation, without its messages.
    /// </summary>
    public AssistantConversationDto Conversation { get; set; } = new();

    /// <summary>
    /// Gets or sets the question.
    /// </summary>
    public AssistantMessageDto Request { get; set; } = new();

    /// <summary>
    /// Gets or sets the answer.
    /// </summary>
    public AssistantMessageDto Response { get; set; } = new();
}
