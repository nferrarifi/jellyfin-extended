using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Database.Implementations;
using Jellyfin.Database.Implementations.Entities;
using MediaBrowser.Controller.Persistence;
using MediaBrowser.Model.Dto;
using Microsoft.EntityFrameworkCore;

namespace Jellyfin.Server.Implementations.Item;

/// <summary>
/// Reads and writes the users' default audio and subtitle languages for series, seasons and movies.
/// </summary>
public class ItemTrackPreferenceRepository : IItemTrackPreferenceRepository
{
    private readonly IDbContextFactory<JellyfinDbContext> _dbProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="ItemTrackPreferenceRepository"/> class.
    /// </summary>
    /// <param name="dbProvider">The database context factory.</param>
    public ItemTrackPreferenceRepository(IDbContextFactory<JellyfinDbContext> dbProvider)
    {
        _dbProvider = dbProvider;
    }

    /// <inheritdoc />
    public ItemTrackPreferenceDto? GetPreference(Guid userId, Guid itemId)
    {
        using var context = _dbProvider.CreateDbContext();
        var entity = context.ItemTrackPreferences
            .AsNoTracking()
            .FirstOrDefault(e => e.UserId.Equals(userId) && e.ItemId.Equals(itemId));

        return entity is null ? null : Map(entity);
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<Guid, ItemTrackPreferenceDto> GetPreferences(Guid userId, IReadOnlyCollection<Guid> itemIds)
    {
        ArgumentNullException.ThrowIfNull(itemIds);

        var ids = itemIds.Where(id => !id.Equals(Guid.Empty)).Distinct().ToArray();
        if (ids.Length == 0)
        {
            return new Dictionary<Guid, ItemTrackPreferenceDto>();
        }

        using var context = _dbProvider.CreateDbContext();
        return context.ItemTrackPreferences
            .AsNoTracking()
            .Where(e => e.UserId.Equals(userId) && ids.Contains(e.ItemId))
            .AsEnumerable()
            .ToDictionary(e => e.ItemId, Map);
    }

    /// <inheritdoc />
    public void SavePreference(Guid userId, Guid itemId, ItemTrackPreferenceDto preference)
    {
        ArgumentNullException.ThrowIfNull(preference);

        if (preference.IsEmpty)
        {
            DeletePreference(userId, itemId);
            return;
        }

        using var context = _dbProvider.CreateDbContext();
        var entity = context.ItemTrackPreferences.FirstOrDefault(e => e.UserId.Equals(userId) && e.ItemId.Equals(itemId));
        if (entity is null)
        {
            entity = new ItemTrackPreference { UserId = userId, ItemId = itemId };
            context.ItemTrackPreferences.Add(entity);
        }

        entity.AudioLanguage = Clean(preference.AudioLanguage);
        entity.DisableSubtitles = preference.DisableSubtitles;
        entity.SubtitleLanguage = preference.DisableSubtitles ? null : Clean(preference.SubtitleLanguage);
        context.SaveChanges();
    }

    /// <inheritdoc />
    public void DeletePreference(Guid userId, Guid itemId)
    {
        using var context = _dbProvider.CreateDbContext();
        context.ItemTrackPreferences
            .Where(e => e.UserId.Equals(userId) && e.ItemId.Equals(itemId))
            .ExecuteDelete();
    }

    private static string? Clean(string? language)
        => string.IsNullOrWhiteSpace(language) ? null : language.Trim();

    private static ItemTrackPreferenceDto Map(ItemTrackPreference entity)
        => new()
        {
            AudioLanguage = entity.AudioLanguage,
            SubtitleLanguage = entity.SubtitleLanguage,
            DisableSubtitles = entity.DisableSubtitles
        };
}
