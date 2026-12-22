using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Database.Implementations;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using MediaBrowser.Controller.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jellyfin.Server.Implementations.Item;

/// <summary>
/// Reads and writes the items users removed from their home page lists, such as Continue Watching and Next Up.
/// </summary>
public class HiddenHomeItemRepository : IHiddenHomeItemRepository
{
    private readonly IDbContextFactory<JellyfinDbContext> _dbProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="HiddenHomeItemRepository"/> class.
    /// </summary>
    /// <param name="dbProvider">The database context factory.</param>
    public HiddenHomeItemRepository(IDbContextFactory<JellyfinDbContext> dbProvider)
    {
        _dbProvider = dbProvider;
    }

    /// <inheritdoc />
    public void Hide(Guid userId, Guid itemId, HomeListKind list)
    {
        using var context = _dbProvider.CreateDbContext();
        if (context.HiddenHomeItems.Any(e => e.UserId.Equals(userId) && e.ItemId.Equals(itemId) && e.List == list))
        {
            return;
        }

        context.HiddenHomeItems.Add(new HiddenHomeItem
        {
            UserId = userId,
            ItemId = itemId,
            List = list,
            DateHidden = DateTime.UtcNow
        });
        context.SaveChanges();
    }

    /// <inheritdoc />
    public bool Unhide(Guid userId, Guid itemId, HomeListKind list)
    {
        using var context = _dbProvider.CreateDbContext();
        return context.HiddenHomeItems
            .Where(e => e.UserId.Equals(userId) && e.ItemId.Equals(itemId) && e.List == list)
            .ExecuteDelete() > 0;
    }

    /// <inheritdoc />
    public bool IsHidden(Guid userId, Guid itemId, HomeListKind list)
    {
        using var context = _dbProvider.CreateDbContext();
        return context.HiddenHomeItems
            .AsNoTracking()
            .Any(e => e.UserId.Equals(userId) && e.ItemId.Equals(itemId) && e.List == list);
    }

    /// <inheritdoc />
    public IReadOnlyList<Guid> GetHiddenItemIds(Guid userId, HomeListKind list)
    {
        using var context = _dbProvider.CreateDbContext();
        return context.HiddenHomeItems
            .AsNoTracking()
            .Where(e => e.UserId.Equals(userId) && e.List == list)
            .Select(e => e.ItemId)
            .ToArray();
    }
}
