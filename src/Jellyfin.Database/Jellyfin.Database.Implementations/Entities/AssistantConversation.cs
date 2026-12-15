using System;
using System.Collections.Generic;

namespace Jellyfin.Database.Implementations.Entities;

/// <summary>
/// A user's conversation with the language assistant about an item, such as an episode. A user has one per item.
/// </summary>
public class AssistantConversation
{
    /// <summary>
    /// Gets or Sets the id.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or Sets the id of the user the conversation belongs to.
    /// </summary>
    public Guid UserId { get; set; }

    /// <summary>
    /// Gets or Sets the user the conversation belongs to.
    /// </summary>
    public User? User { get; set; }

    /// <summary>
    /// Gets or Sets the id of the item the conversation is about.
    /// </summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// Gets or Sets the item the conversation is about.
    /// </summary>
    public BaseItemEntity? Item { get; set; }

    /// <summary>
    /// Gets or Sets the id of the item's series, when it is an episode, so a series' conversations can be found.
    /// </summary>
    public Guid? SeriesId { get; set; }

    /// <summary>
    /// Gets or Sets the id of the item's season, when it is an episode.
    /// </summary>
    public Guid? SeasonId { get; set; }

    /// <summary>
    /// Gets or Sets a name the user gave the conversation, if any.
    /// </summary>
    public string? Title { get; set; }

    /// <summary>
    /// Gets or Sets when the conversation was started.
    /// </summary>
    public DateTime DateCreated { get; set; }

    /// <summary>
    /// Gets or Sets when the conversation last changed.
    /// </summary>
    public DateTime DateModified { get; set; }

    /// <summary>
    /// Gets the conversation's messages.
    /// </summary>
    public ICollection<AssistantMessage> Messages { get; } = new List<AssistantMessage>();
}
