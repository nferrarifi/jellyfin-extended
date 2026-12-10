using System;
using System.Collections.Generic;
using MediaBrowser.Model.Entities;

namespace MediaBrowser.Controller.Persistence;

/// <summary>
/// Reads and writes the other titles items are known by.
/// </summary>
/// <remarks>
/// Titles are also written when an item is saved with <see cref="Entities.BaseItem.AlternateTitles"/> set.
/// </remarks>
public interface IAlternateTitleRepository
{
    /// <summary>
    /// Gets the alternate titles of an item.
    /// </summary>
    /// <param name="itemId">The item id.</param>
    /// <returns>The item's alternate titles, empty when it has none.</returns>
    IReadOnlyList<AlternateTitle> GetAlternateTitles(Guid itemId);

    /// <summary>
    /// Gets the alternate titles of several items at once.
    /// </summary>
    /// <param name="itemIds">The item ids.</param>
    /// <returns>The alternate titles of each requested item. Items without titles map to an empty list.</returns>
    IReadOnlyDictionary<Guid, IReadOnlyList<AlternateTitle>> GetAlternateTitles(IReadOnlyCollection<Guid> itemIds);

    /// <summary>
    /// Replaces the alternate titles of an item.
    /// </summary>
    /// <param name="itemId">The item id.</param>
    /// <param name="titles">The new titles. An empty list removes every title.</param>
    void SaveAlternateTitles(Guid itemId, IReadOnlyList<AlternateTitle> titles);

    /// <summary>
    /// Removes every alternate title of an item.
    /// </summary>
    /// <param name="itemId">The item id.</param>
    void DeleteAlternateTitles(Guid itemId);
}
