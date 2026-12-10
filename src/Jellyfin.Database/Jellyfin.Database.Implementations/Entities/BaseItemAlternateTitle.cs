using System;

namespace Jellyfin.Database.Implementations.Entities;

/// <summary>
/// Another title a BaseItem is known by, as given by a metadata provider.
/// </summary>
public class BaseItemAlternateTitle
{
    /// <summary>
    /// Gets or Sets the reference ItemId.
    /// </summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// Gets or Sets the reference BaseItem.
    /// </summary>
    public BaseItemEntity? Item { get; set; }

    /// <summary>
    /// Gets or Sets the title.
    /// </summary>
    public required string Title { get; set; }

    /// <summary>
    /// Gets or Sets the country the title is used in, as an ISO 3166-1 code.
    /// </summary>
    public string? CountryCode { get; set; }

    /// <summary>
    /// Gets or Sets the kind of title as given by the metadata provider, e.g. Romaji.
    /// </summary>
    public string? Type { get; set; }
}
