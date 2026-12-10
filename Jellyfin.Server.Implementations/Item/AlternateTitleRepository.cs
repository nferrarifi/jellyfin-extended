using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Database.Implementations;
using MediaBrowser.Controller.Persistence;
using MediaBrowser.Model.Entities;
using Microsoft.EntityFrameworkCore;

namespace Jellyfin.Server.Implementations.Item;

/// <summary>
/// Reads and writes the other titles items are known by.
/// </summary>
public class AlternateTitleRepository : IAlternateTitleRepository
{
    private readonly IDbContextFactory<JellyfinDbContext> _dbProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="AlternateTitleRepository"/> class.
    /// </summary>
    /// <param name="dbProvider">The database context factory.</param>
    public AlternateTitleRepository(IDbContextFactory<JellyfinDbContext> dbProvider)
    {
        _dbProvider = dbProvider;
    }

    /// <inheritdoc />
    public IReadOnlyList<AlternateTitle> GetAlternateTitles(Guid itemId)
    {
        using var context = _dbProvider.CreateDbContext();
        return context.BaseItemAlternateTitles
            .AsNoTracking()
            .Where(e => e.ItemId.Equals(itemId))
            .AsEnumerable()
            .Select(BaseItemMapper.MapAlternateTitle)
            .ToArray();
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<Guid, IReadOnlyList<AlternateTitle>> GetAlternateTitles(IReadOnlyCollection<Guid> itemIds)
    {
        ArgumentNullException.ThrowIfNull(itemIds);

        var result = itemIds.Distinct().ToDictionary(id => id, _ => (IReadOnlyList<AlternateTitle>)[]);
        if (result.Count == 0)
        {
            return result;
        }

        using var context = _dbProvider.CreateDbContext();
        var titles = context.BaseItemAlternateTitles
            .AsNoTracking()
            .WhereOneOrMany(result.Keys.ToArray(), e => e.ItemId)
            .AsEnumerable()
            .GroupBy(e => e.ItemId);

        foreach (var group in titles)
        {
            result[group.Key] = group.Select(BaseItemMapper.MapAlternateTitle).ToArray();
        }

        return result;
    }

    /// <inheritdoc />
    public void SaveAlternateTitles(Guid itemId, IReadOnlyList<AlternateTitle> titles)
    {
        ArgumentNullException.ThrowIfNull(titles);

        using var context = _dbProvider.CreateDbContext();
        using var transaction = context.Database.BeginTransaction();
        context.BaseItemAlternateTitles.Where(e => e.ItemId.Equals(itemId)).ExecuteDelete();
        context.BaseItemAlternateTitles.AddRange(BaseItemMapper.MapAlternateTitlesToEntities(itemId, titles));
        context.SaveChanges();
        transaction.Commit();
    }

    /// <inheritdoc />
    public void DeleteAlternateTitles(Guid itemId)
    {
        using var context = _dbProvider.CreateDbContext();
        context.BaseItemAlternateTitles.Where(e => e.ItemId.Equals(itemId)).ExecuteDelete();
    }
}
