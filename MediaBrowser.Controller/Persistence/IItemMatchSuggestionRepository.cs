using System;
using MediaBrowser.Model.Dto;

namespace MediaBrowser.Controller.Persistence;

/// <summary>
/// Reads and writes the marks on series and movies whose match to the catalog was ambiguous.
/// </summary>
public interface IItemMatchSuggestionRepository
{
    /// <summary>
    /// Gets the mark on an item.
    /// </summary>
    /// <param name="itemId">The item id.</param>
    /// <returns>The mark, or null when the item has none or the user dismissed it.</returns>
    MatchSuggestionDto? Get(Guid itemId);

    /// <summary>
    /// Marks an item, replacing any previous mark. An item whose undecided mark was dismissed is not marked again.
    /// </summary>
    /// <param name="suggestion">The mark.</param>
    void Save(MatchSuggestionDto suggestion);

    /// <summary>
    /// Dismisses the mark on an item. A mark on an item that has no match is kept as dismissed, so the next scan
    /// does not mark it again; the mark of an item that has one is removed.
    /// </summary>
    /// <param name="itemId">The item id.</param>
    void Dismiss(Guid itemId);

    /// <summary>
    /// Removes the mark on an item, dismissed or not.
    /// </summary>
    /// <param name="itemId">The item id.</param>
    void Remove(Guid itemId);

    /// <summary>
    /// Removes the mark on an item that has no match, once a later lookup found one.
    /// </summary>
    /// <param name="itemId">The item id.</param>
    void RemoveUndecided(Guid itemId);
}
