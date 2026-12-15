using System;
using System.Collections.Generic;

namespace MediaBrowser.Model.Assistant;

/// <summary>
/// A conversation with the language assistant about an item, such as an episode.
/// </summary>
public class AssistantConversationDto
{
    /// <summary>
    /// Gets or sets the id.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the id of the item it is about.
    /// </summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// Gets or sets the item's name, such as the episode's title.
    /// </summary>
    public string? ItemName { get; set; }

    /// <summary>
    /// Gets or sets the id of the item's series, for an episode.
    /// </summary>
    public Guid? SeriesId { get; set; }

    /// <summary>
    /// Gets or sets the series' name, for an episode.
    /// </summary>
    public string? SeriesName { get; set; }

    /// <summary>
    /// Gets or sets the id of the item's season, for an episode.
    /// </summary>
    public Guid? SeasonId { get; set; }

    /// <summary>
    /// Gets or sets the season number, for an episode.
    /// </summary>
    public int? SeasonNumber { get; set; }

    /// <summary>
    /// Gets or sets the episode number, for an episode.
    /// </summary>
    public int? EpisodeNumber { get; set; }

    /// <summary>
    /// Gets or sets a name the user gave the conversation, if any.
    /// </summary>
    public string? Title { get; set; }

    /// <summary>
    /// Gets or sets when it was started.
    /// </summary>
    public DateTime DateCreated { get; set; }

    /// <summary>
    /// Gets or sets when it last changed.
    /// </summary>
    public DateTime DateModified { get; set; }

    /// <summary>
    /// Gets or sets how many messages it has.
    /// </summary>
    public int MessageCount { get; set; }

    /// <summary>
    /// Gets or sets the messages, oldest first, when they were asked for.
    /// </summary>
    public IReadOnlyList<AssistantMessageDto>? Messages { get; set; }
}
