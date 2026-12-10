namespace MediaBrowser.Model.Entities;

/// <summary>
/// Another title an item is known by, such as its romanized or regional title.
/// </summary>
public class AlternateTitle
{
    /// <summary>
    /// Gets or sets the title.
    /// </summary>
    public required string Title { get; set; }

    /// <summary>
    /// Gets or sets the country the title is used in, as an ISO 3166-1 code.
    /// </summary>
    public string? CountryCode { get; set; }

    /// <summary>
    /// Gets or sets the kind of title as given by the metadata provider, e.g. <c>Romaji</c>.
    /// </summary>
    public string? Type { get; set; }
}
