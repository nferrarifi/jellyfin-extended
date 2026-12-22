using System;
using System.Collections.Generic;
using Jellyfin.Database.Implementations.Enums;

namespace MediaBrowser.Controller.Persistence;

/// <summary>
/// Reads and writes the items users removed from their home page lists, such as Continue Watching and Next Up.
/// </summary>
public interface IHiddenHomeItemRepository
{
    /// <summary>
    /// Hides an item from one of a user's home page lists. Hiding a hidden item changes nothing.
    /// </summary>
    /// <param name="userId">The user id.</param>
    /// <param name="itemId">The item id.</param>
    /// <param name="list">The list.</param>
    void Hide(Guid userId, Guid itemId, HomeListKind list);

    /// <summary>
    /// Shows an item in one of a user's home page lists again.
    /// </summary>
    /// <param name="userId">The user id.</param>
    /// <param name="itemId">The item id.</param>
    /// <param name="list">The list.</param>
    /// <returns><c>true</c> when the item was hidden; otherwise <c>false</c>.</returns>
    bool Unhide(Guid userId, Guid itemId, HomeListKind list);

    /// <summary>
    /// Gets whether an item is hidden from one of a user's home page lists.
    /// </summary>
    /// <param name="userId">The user id.</param>
    /// <param name="itemId">The item id.</param>
    /// <param name="list">The list.</param>
    /// <returns><c>true</c> when the item is hidden.</returns>
    bool IsHidden(Guid userId, Guid itemId, HomeListKind list);

    /// <summary>
    /// Gets the ids of the items hidden from one of a user's home page lists.
    /// </summary>
    /// <param name="userId">The user id.</param>
    /// <param name="list">The list.</param>
    /// <returns>The item ids.</returns>
    IReadOnlyList<Guid> GetHiddenItemIds(Guid userId, HomeListKind list);
}
