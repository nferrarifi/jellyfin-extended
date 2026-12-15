namespace Jellyfin.LanguageAssistant.Configuration;

/// <summary>
/// The language assistant's settings, kept in the server's <c>assistant.xml</c>.
/// </summary>
public class AssistantOptions
{
    /// <summary>
    /// The model used when none is set: Google's name for its latest Flash model, which is quick and cheap.
    /// </summary>
    public const string DefaultModel = "gemini-flash-latest";

    /// <summary>
    /// Gets or sets a value indicating whether the assistant can be used.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets the Gemini API key.
    /// </summary>
    public string? ApiKey { get; set; }

    /// <summary>
    /// Gets or sets the Gemini model that answers.
    /// </summary>
    public string Model { get; set; } = DefaultModel;
}
