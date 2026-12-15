namespace MediaBrowser.Model.Assistant;

/// <summary>
/// A Gemini model the assistant can use.
/// </summary>
public class AssistantModelDto
{
    /// <summary>
    /// Gets or sets the model's id, as it is saved in the settings, such as <c>gemini-flash-latest</c>.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the model's name, as Google shows it, such as <c>Gemini Flash Latest</c>.
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets Google's description of the model.
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets the most tokens the model takes in one request.
    /// </summary>
    public int? InputTokenLimit { get; set; }

    /// <summary>
    /// Gets or sets the kind of model.
    /// </summary>
    public AssistantModelFamily Family { get; set; } = AssistantModelFamily.Other;

    /// <summary>
    /// Gets or sets a value indicating whether the id always points at Google's current version, such as
    /// <c>gemini-flash-latest</c>.
    /// </summary>
    public bool IsLatest { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the model is a preview or experiment, which can change or go away.
    /// </summary>
    public bool IsPreview { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the model is the one recommended for the assistant.
    /// </summary>
    public bool IsRecommended { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the model is in the short list shown at first: for each kind,
    /// the one that keeps up to date and the newest stable version. The rest show when all models are asked for.
    /// </summary>
    public bool IsFeatured { get; set; }
}
