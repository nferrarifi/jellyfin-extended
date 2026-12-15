using System;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;

namespace Jellyfin.LanguageAssistant;

/// <summary>
/// What the assistant is told about the video a conversation is about.
/// </summary>
/// <param name="ItemId">The item's id.</param>
/// <param name="Name">The item's name, such as the episode's title.</param>
/// <param name="SeriesId">The series' id, for an episode.</param>
/// <param name="SeriesName">The series' name, for an episode.</param>
/// <param name="SeasonId">The season's id, for an episode.</param>
/// <param name="SeasonNumber">The season number, for an episode.</param>
/// <param name="EpisodeNumber">The episode number, for an episode.</param>
/// <param name="EpisodeNumberEnd">The last episode number, for a file with several episodes.</param>
/// <param name="ProductionYear">The year it came out, if known.</param>
internal sealed record AssistantItemInfo(
    Guid ItemId,
    string? Name,
    Guid? SeriesId,
    string? SeriesName,
    Guid? SeasonId,
    int? SeasonNumber,
    int? EpisodeNumber,
    int? EpisodeNumberEnd,
    int? ProductionYear)
{
    /// <summary>
    /// Gets what is known about an item.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <returns>The information.</returns>
    public static AssistantItemInfo From(BaseItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (item is Episode episode)
        {
            return new AssistantItemInfo(
                episode.Id,
                episode.Name,
                ToNullable(episode.SeriesId),
                episode.SeriesName,
                ToNullable(episode.SeasonId),
                episode.ParentIndexNumber,
                episode.IndexNumber,
                episode.IndexNumberEnd,
                episode.ProductionYear);
        }

        return new AssistantItemInfo(item.Id, item.Name, null, null, null, null, null, null, item.ProductionYear);
    }

    private static Guid? ToNullable(Guid id) => id.Equals(Guid.Empty) ? null : id;
}
