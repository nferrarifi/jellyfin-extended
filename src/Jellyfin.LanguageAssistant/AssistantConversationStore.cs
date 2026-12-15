using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Database.Implementations;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Microsoft.EntityFrameworkCore;
using AssistantConversationQuery = MediaBrowser.Model.Assistant.AssistantConversationQuery;

namespace Jellyfin.LanguageAssistant;

/// <summary>
/// Reads and writes the conversations with the language assistant. A user has one conversation per item.
/// </summary>
internal sealed class AssistantConversationStore
{
    private readonly IDbContextFactory<JellyfinDbContext> _dbProvider;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="AssistantConversationStore"/> class.
    /// </summary>
    /// <param name="dbProvider">The database context factory.</param>
    /// <param name="timeProvider">The clock.</param>
    public AssistantConversationStore(IDbContextFactory<JellyfinDbContext> dbProvider, TimeProvider timeProvider)
    {
        _dbProvider = dbProvider;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Lists a user's conversations, the most recently changed first.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="query">Which conversations.</param>
    /// <returns>The conversations with their message counts, and how many there are in all.</returns>
    public (IReadOnlyList<(AssistantConversation Conversation, int MessageCount)> Items, int TotalCount) List(Guid userId, AssistantConversationQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        using var context = _dbProvider.CreateDbContext();
        var conversations = Filter(context.AssistantConversations.AsNoTracking(), userId, query);
        var total = conversations.Count();

        IQueryable<AssistantConversation> page = conversations
            .OrderByDescending(c => c.DateModified)
            .ThenBy(c => c.Id);
        if (query.StartIndex is int start && start > 0)
        {
            page = page.Skip(start);
        }

        if (query.Limit is int limit && limit >= 0)
        {
            page = page.Take(limit);
        }

        var items = page
            .Select(c => new { Conversation = c, MessageCount = c.Messages.Count })
            .AsEnumerable()
            .Select(r => (r.Conversation, r.MessageCount))
            .ToList();
        return (items, total);
    }

    /// <summary>
    /// Gets a user's conversation about an item, with its messages in order.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="itemId">The item.</param>
    /// <returns>The conversation, or <c>null</c> when there is none.</returns>
    public AssistantConversation? Get(Guid userId, Guid itemId)
    {
        using var context = _dbProvider.CreateDbContext();
        return context.AssistantConversations
            .AsNoTracking()
            .Include(c => c.Messages.OrderBy(m => m.Id))
            .FirstOrDefault(c => c.UserId.Equals(userId) && c.ItemId.Equals(itemId));
    }

    /// <summary>
    /// Gets the latest messages of a user's conversation about an item, oldest first.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="count">The most messages to get.</param>
    /// <returns>The messages.</returns>
    public IReadOnlyList<AssistantMessage> GetLatestMessages(Guid userId, Guid itemId, int count)
    {
        using var context = _dbProvider.CreateDbContext();
        var latest = context.AssistantMessages
            .AsNoTracking()
            .Where(m => m.Conversation!.UserId.Equals(userId) && m.Conversation.ItemId.Equals(itemId))
            .OrderByDescending(m => m.Id)
            .Take(count)
            .ToList();
        latest.Reverse();
        return latest;
    }

    /// <summary>
    /// Starts a user's conversation about an item, or gets the one already there.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="item">The item.</param>
    /// <param name="title">A name for a new conversation, if any.</param>
    /// <returns>The conversation, its message count, and whether it is new.</returns>
    public (AssistantConversation Conversation, int MessageCount, bool IsNew) GetOrCreate(Guid userId, AssistantItemInfo item, string? title)
    {
        ArgumentNullException.ThrowIfNull(item);

        using var context = _dbProvider.CreateDbContext();
        var existing = context.AssistantConversations
            .AsNoTracking()
            .Where(c => c.UserId.Equals(userId) && c.ItemId.Equals(item.ItemId))
            .Select(c => new { Conversation = c, MessageCount = c.Messages.Count })
            .FirstOrDefault();
        if (existing is not null)
        {
            return (existing.Conversation, existing.MessageCount, false);
        }

        var conversation = NewConversation(userId, item, CleanTitle(title));
        context.AssistantConversations.Add(conversation);
        try
        {
            context.SaveChanges();
        }
        catch (DbUpdateException)
        {
            // Started at the same time by another request
            var other = Get(userId, item.ItemId);
            if (other is null)
            {
                throw;
            }

            return (other, other.Messages.Count, false);
        }

        return (conversation, 0, true);
    }

    /// <summary>
    /// Renames a user's conversation about an item.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="title">The new name, or empty to remove it.</param>
    /// <returns>The conversation and its message count, or <c>null</c> when there is none.</returns>
    public (AssistantConversation Conversation, int MessageCount)? SetTitle(Guid userId, Guid itemId, string? title)
    {
        using var context = _dbProvider.CreateDbContext();
        var conversation = context.AssistantConversations.FirstOrDefault(c => c.UserId.Equals(userId) && c.ItemId.Equals(itemId));
        if (conversation is null)
        {
            return null;
        }

        conversation.Title = CleanTitle(title);
        conversation.DateModified = Now();
        context.SaveChanges();
        return (conversation, context.AssistantMessages.Count(m => m.ConversationId.Equals(conversation.Id)));
    }

    /// <summary>
    /// Deletes a user's conversations, with their messages.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="query">Which conversations.</param>
    /// <returns>How many were deleted.</returns>
    public int Delete(Guid userId, AssistantConversationQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        using var context = _dbProvider.CreateDbContext();
        using var transaction = context.Database.BeginTransaction();
        var ids = Filter(context.AssistantConversations, userId, query).Select(c => c.Id).ToList();
        context.AssistantMessages.Where(m => ids.Contains(m.ConversationId)).ExecuteDelete();
        var deleted = context.AssistantConversations.Where(c => ids.Contains(c.Id)).ExecuteDelete();
        transaction.Commit();
        return deleted;
    }

    /// <summary>
    /// Deletes a message of a user's conversation about an item.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="messageId">The message.</param>
    /// <returns>Whether there was one.</returns>
    public bool DeleteMessage(Guid userId, Guid itemId, long messageId)
    {
        using var context = _dbProvider.CreateDbContext();
        var message = context.AssistantMessages
            .Include(m => m.Conversation)
            .FirstOrDefault(m => m.Id == messageId && m.Conversation!.UserId.Equals(userId) && m.Conversation.ItemId.Equals(itemId));
        if (message is null)
        {
            return false;
        }

        context.AssistantMessages.Remove(message);
        message.Conversation!.DateModified = Now();
        context.SaveChanges();
        return true;
    }

    /// <summary>
    /// Saves a question and its answer in a user's conversation about an item, which is started when there is none.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="item">The item.</param>
    /// <param name="request">The question.</param>
    /// <param name="response">The answer.</param>
    /// <returns>The conversation and its message count, with the two messages, as saved.</returns>
    public (AssistantConversation Conversation, int MessageCount) AddTurn(Guid userId, AssistantItemInfo item, AssistantMessage request, AssistantMessage response)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(response);

        using var context = _dbProvider.CreateDbContext();
        using var transaction = context.Database.BeginTransaction();
        var now = Now();
        var conversation = context.AssistantConversations.FirstOrDefault(c => c.UserId.Equals(userId) && c.ItemId.Equals(item.ItemId));
        if (conversation is null)
        {
            conversation = NewConversation(userId, item, null);
            context.AssistantConversations.Add(conversation);
        }

        // An episode can move to another season or series
        conversation.SeriesId = item.SeriesId;
        conversation.SeasonId = item.SeasonId;
        conversation.DateModified = now;

        request.Role = AssistantMessageRole.Request;
        request.ConversationId = conversation.Id;
        request.DateCreated = now;
        response.Role = AssistantMessageRole.Response;
        response.ConversationId = conversation.Id;
        response.DateCreated = now;

        // Saved one after the other, so the answer's id is after the question's
        context.AssistantMessages.Add(request);
        context.SaveChanges();
        context.AssistantMessages.Add(response);
        context.SaveChanges();
        transaction.Commit();

        return (conversation, context.AssistantMessages.Count(m => m.ConversationId.Equals(conversation.Id)));
    }

    private static IQueryable<AssistantConversation> Filter(IQueryable<AssistantConversation> conversations, Guid userId, AssistantConversationQuery query)
    {
        conversations = conversations.Where(c => c.UserId.Equals(userId));
        if (query.ItemId is Guid itemId)
        {
            conversations = conversations.Where(c => c.ItemId.Equals(itemId));
        }

        if (query.SeasonId is Guid seasonId)
        {
            conversations = conversations.Where(c => c.SeasonId.HasValue && c.SeasonId.Value.Equals(seasonId));
        }

        if (query.SeriesId is Guid seriesId)
        {
            conversations = conversations.Where(c => c.SeriesId.HasValue && c.SeriesId.Value.Equals(seriesId));
        }

        return conversations;
    }

    private static string? CleanTitle(string? title) => string.IsNullOrWhiteSpace(title) ? null : title.Trim();

    private AssistantConversation NewConversation(Guid userId, AssistantItemInfo item, string? title)
    {
        var now = Now();
        return new AssistantConversation
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            ItemId = item.ItemId,
            SeriesId = item.SeriesId,
            SeasonId = item.SeasonId,
            Title = title,
            DateCreated = now,
            DateModified = now
        };
    }

    private DateTime Now() => _timeProvider.GetUtcNow().UtcDateTime;
}
