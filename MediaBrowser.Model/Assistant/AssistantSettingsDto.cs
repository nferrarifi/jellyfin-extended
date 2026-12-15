namespace MediaBrowser.Model.Assistant;

/// <summary>
/// The language assistant's settings, as they are shown: the API key itself is never sent back.
/// </summary>
public class AssistantSettingsDto
{
    /// <summary>
    /// Gets or sets a value indicating whether the assistant can be used.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets or sets the Gemini model that answers, such as <c>gemini-flash-latest</c>.
    /// </summary>
    public string Model { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether an API key is set.
    /// </summary>
    public bool HasApiKey { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the assistant is ready to answer: enabled, with an API key.
    /// </summary>
    public bool IsAvailable { get; set; }
}
