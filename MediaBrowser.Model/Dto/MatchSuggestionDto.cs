using System;
using System.Collections.Generic;
using MediaBrowser.Model.Providers;

namespace MediaBrowser.Model.Dto;

/// <summary>
/// Why an item's match was marked for the user to review.
/// </summary>
public enum MatchSuggestionReason
{
    /// <summary>
    /// Several candidates fitted equally well. One of them was applied, and the others are offered as alternatives.
    /// </summary>
    Tied = 0,

    /// <summary>
    /// Several candidates fitted and none could be told apart, so nothing was applied.
    /// </summary>
    Undecided = 1
}

/// <summary>
/// A mark on a series or a movie whose match to the catalog was ambiguous, with the candidates the user can choose from.
/// </summary>
public class MatchSuggestionDto
{
    /// <summary>
    /// Gets or sets the id of the item the mark is on.
    /// </summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// Gets or sets why the item was marked.
    /// </summary>
    public MatchSuggestionReason Reason { get; set; }

    /// <summary>
    /// Gets or sets the candidates, best first. Each can be sent back to apply it to the item.
    /// </summary>
    public IReadOnlyList<RemoteSearchResult> Candidates { get; set; } = Array.Empty<RemoteSearchResult>();

    /// <summary>
    /// Gets or sets when the item was marked.
    /// </summary>
    public DateTime DateCreated { get; set; }
}
