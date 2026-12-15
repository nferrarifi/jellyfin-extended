namespace MediaBrowser.Model.Assistant;

/// <summary>
/// The kind of a Gemini model, by how capable, fast and costly it is.
/// </summary>
public enum AssistantModelFamily
{
    /// <summary>
    /// Fast, inexpensive models, which suit questions about a line. Recommended.
    /// </summary>
    Flash = 0,

    /// <summary>
    /// The fastest and least expensive models, a little less nuanced.
    /// </summary>
    Lite = 1,

    /// <summary>
    /// The most capable models: slower, more costly, and with lower free limits.
    /// </summary>
    Pro = 2,

    /// <summary>
    /// Other models, such as Gemma, which suit this less.
    /// </summary>
    Other = 3
}
