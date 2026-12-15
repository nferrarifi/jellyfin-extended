namespace MediaBrowser.Model.Assistant;

/// <summary>
/// Changes to a conversation with the language assistant.
/// </summary>
public class AssistantConversationUpdateDto
{
    /// <summary>
    /// Gets or sets the conversation's name. Empty removes it.
    /// </summary>
    public string? Title { get; set; }
}
