using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Jellyfin.Database.Implementations;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Extensions.Json;
using MediaBrowser.Controller.Persistence;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Providers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Server.Implementations.Item;

/// <summary>
/// Reads and writes the marks on series and movies whose match to the catalog was ambiguous.
/// </summary>
public class ItemMatchSuggestionRepository : IItemMatchSuggestionRepository
{
    private readonly IDbContextFactory<JellyfinDbContext> _dbProvider;
    private readonly ILogger<ItemMatchSuggestionRepository> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ItemMatchSuggestionRepository"/> class.
    /// </summary>
    /// <param name="dbProvider">The database context factory.</param>
    /// <param name="logger">The logger.</param>
    public ItemMatchSuggestionRepository(
        IDbContextFactory<JellyfinDbContext> dbProvider,
        ILogger<ItemMatchSuggestionRepository> logger)
    {
        _dbProvider = dbProvider;
        _logger = logger;
    }

    /// <inheritdoc />
    public MatchSuggestionDto? Get(Guid itemId)
    {
        using var context = _dbProvider.CreateDbContext();
        var entity = context.ItemMatchSuggestions
            .AsNoTracking()
            .FirstOrDefault(e => e.ItemId.Equals(itemId) && !e.Dismissed);

        return entity is null ? null : Map(entity);
    }

    /// <inheritdoc />
    public void Save(MatchSuggestionDto suggestion)
    {
        ArgumentNullException.ThrowIfNull(suggestion);

        using var context = _dbProvider.CreateDbContext();
        var entity = context.ItemMatchSuggestions.FirstOrDefault(e => e.ItemId.Equals(suggestion.ItemId));
        if (entity is not null && entity.Dismissed)
        {
            // The user already said to leave this item as it is
            return;
        }

        if (entity is null)
        {
            entity = new ItemMatchSuggestion { ItemId = suggestion.ItemId };
            context.ItemMatchSuggestions.Add(entity);
        }

        entity.Reason = (int)suggestion.Reason;
        entity.CandidatesJson = JsonSerializer.Serialize(suggestion.Candidates, JsonDefaults.Options);
        entity.DateCreated = suggestion.DateCreated == default ? DateTime.UtcNow : suggestion.DateCreated;
        context.SaveChanges();
    }

    /// <inheritdoc />
    public void Dismiss(Guid itemId)
    {
        using var context = _dbProvider.CreateDbContext();
        var entity = context.ItemMatchSuggestions.FirstOrDefault(e => e.ItemId.Equals(itemId));
        if (entity is null)
        {
            return;
        }

        if (entity.Reason == (int)MatchSuggestionReason.Undecided)
        {
            // Nothing was matched, so the next scan would mark the item again without this
            entity.Dismissed = true;
        }
        else
        {
            context.ItemMatchSuggestions.Remove(entity);
        }

        context.SaveChanges();
    }

    /// <inheritdoc />
    public void Remove(Guid itemId)
    {
        using var context = _dbProvider.CreateDbContext();
        context.ItemMatchSuggestions.Where(e => e.ItemId.Equals(itemId)).ExecuteDelete();
    }

    /// <inheritdoc />
    public void RemoveUndecided(Guid itemId)
    {
        using var context = _dbProvider.CreateDbContext();
        context.ItemMatchSuggestions
            .Where(e => e.ItemId.Equals(itemId) && e.Reason == (int)MatchSuggestionReason.Undecided)
            .ExecuteDelete();
    }

    private MatchSuggestionDto Map(ItemMatchSuggestion entity)
    {
        IReadOnlyList<RemoteSearchResult> candidates;
        try
        {
            candidates = JsonSerializer.Deserialize<RemoteSearchResult[]>(entity.CandidatesJson, JsonDefaults.Options) ?? [];
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "The candidates of the match mark on item {ItemId} are unreadable", entity.ItemId);
            candidates = [];
        }

        return new MatchSuggestionDto
        {
            ItemId = entity.ItemId,
            Reason = Enum.IsDefined((MatchSuggestionReason)entity.Reason) ? (MatchSuggestionReason)entity.Reason : MatchSuggestionReason.Tied,
            Candidates = candidates,
            DateCreated = entity.DateCreated
        };
    }
}
