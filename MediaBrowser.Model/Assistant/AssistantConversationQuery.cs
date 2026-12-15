using System;

namespace MediaBrowser.Model.Assistant;

/// <summary>
/// Which of a user's conversations with the language assistant to list. Filters that are set must all match.
/// </summary>
public class AssistantConversationQuery
{
    /// <summary>
    /// Gets or sets the item, such as an episode or a movie.
    /// </summary>
    public Guid? ItemId { get; set; }

    /// <summary>
    /// Gets or sets the season, to list its episodes' conversations.
    /// </summary>
    public Guid? SeasonId { get; set; }

    /// <summary>
    /// Gets or sets the series, to list its episodes' conversations.
    /// </summary>
    public Guid? SeriesId { get; set; }

    /// <summary>
    /// Gets or sets how many conversations to skip.
    /// </summary>
    public int? StartIndex { get; set; }

    /// <summary>
    /// Gets or sets the most conversations to list.
    /// </summary>
    public int? Limit { get; set; }
}
