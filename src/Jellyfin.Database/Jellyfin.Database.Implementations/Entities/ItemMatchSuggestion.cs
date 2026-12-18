using System;

namespace Jellyfin.Database.Implementations.Entities;

/// <summary>
/// A mark on a series or a movie whose match to the catalog was ambiguous.
/// </summary>
public class ItemMatchSuggestion
{
    /// <summary>
    /// Gets or Sets the id of the marked item.
    /// </summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// Gets or Sets the marked item.
    /// </summary>
    public BaseItemEntity? Item { get; set; }

    /// <summary>
    /// Gets or Sets why the item was marked: 0 when a candidate was applied, 1 when none was.
    /// </summary>
    public int Reason { get; set; }

    /// <summary>
    /// Gets or Sets the candidates the user can choose from, as JSON.
    /// </summary>
    public string CandidatesJson { get; set; } = "[]";

    /// <summary>
    /// Gets or Sets a value indicating whether the user dismissed the mark of an item that has no match,
    /// so that it is not marked again.
    /// </summary>
    public bool Dismissed { get; set; }

    /// <summary>
    /// Gets or Sets when the item was marked.
    /// </summary>
    public DateTime DateCreated { get; set; }
}
