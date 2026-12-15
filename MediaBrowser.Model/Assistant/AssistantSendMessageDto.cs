using System.ComponentModel.DataAnnotations;

namespace MediaBrowser.Model.Assistant;

/// <summary>
/// A question to the language assistant.
/// </summary>
public class AssistantSendMessageDto
{
    /// <summary>
    /// Gets or sets the question.
    /// </summary>
    [Required]
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the subtitle line it is about, if any.
    /// </summary>
    public AssistantLineContextDto? Line { get; set; }
}
