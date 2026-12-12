using System;
using System.Collections.Generic;
using MediaBrowser.Model.Dto;

namespace MediaBrowser.Controller.Persistence;

/// <summary>
/// Reads and writes the users' default audio and subtitle languages for series, seasons and movies.
/// </summary>
public interface IItemTrackPreferenceRepository
{
    /// <summary>
    /// Gets a user's preference for an item.
    /// </summary>
    /// <param name="userId">The user id.</param>
    /// <param name="itemId">The item id.</param>
    /// <returns>The preference, or null when the user has none for the item.</returns>
    ItemTrackPreferenceDto? GetPreference(Guid userId, Guid itemId);

    /// <summary>
    /// Gets a user's preferences for several items at once.
    /// </summary>
    /// <param name="userId">The user id.</param>
    /// <param name="itemIds">The item ids.</param>
    /// <returns>The preferences found, by item id. Items without one are left out.</returns>
    IReadOnlyDictionary<Guid, ItemTrackPreferenceDto> GetPreferences(Guid userId, IReadOnlyCollection<Guid> itemIds);

    /// <summary>
    /// Saves a user's preference for an item, replacing any previous one. An empty preference removes it.
    /// </summary>
    /// <param name="userId">The user id.</param>
    /// <param name="itemId">The item id.</param>
    /// <param name="preference">The preference.</param>
    void SavePreference(Guid userId, Guid itemId, ItemTrackPreferenceDto preference);

    /// <summary>
    /// Removes a user's preference for an item.
    /// </summary>
    /// <param name="userId">The user id.</param>
    /// <param name="itemId">The item id.</param>
    void DeletePreference(Guid userId, Guid itemId);
}
