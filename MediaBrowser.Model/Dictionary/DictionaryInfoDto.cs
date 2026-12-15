namespace MediaBrowser.Model.Dictionary;

/// <summary>
/// What a dictionary is and whether it can be used.
/// </summary>
public class DictionaryInfoDto
{
    /// <summary>
    /// Gets or sets whether the dictionary can be used.
    /// </summary>
    public DictionaryStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the number of words in the dictionary, once it is ready.
    /// </summary>
    public int EntryCount { get; set; }

    /// <summary>
    /// Gets or sets the date the dictionary's data was published, such as 2026-12-15, if known.
    /// </summary>
    public string? DataDate { get; set; }

    /// <summary>
    /// Gets or sets the credit for the dictionary's data, which has to be shown with it.
    /// </summary>
    public string Attribution { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the address of the page about the data and its licence.
    /// </summary>
    public string AttributionUrl { get; set; } = string.Empty;
}
