namespace MediaBrowser.Model.Assistant;

/// <summary>
/// Changes to the language assistant's settings. Values that are not set are kept.
/// </summary>
public class AssistantSettingsUpdateDto
{
    /// <summary>
    /// Gets or sets a value indicating whether the assistant can be used.
    /// </summary>
    public bool? Enabled { get; set; }

    /// <summary>
    /// Gets or sets the Gemini model that answers. Empty goes back to the default.
    /// </summary>
    public string? Model { get; set; }

    /// <summary>
    /// Gets or sets the Gemini API key. Empty removes it.
    /// </summary>
    public string? ApiKey { get; set; }
}
