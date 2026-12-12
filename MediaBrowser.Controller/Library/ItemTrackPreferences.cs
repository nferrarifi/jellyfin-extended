using System;
using System.Collections.Generic;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Model.Dto;

namespace MediaBrowser.Controller.Library;

/// <summary>
/// Works out which of a user's default audio and subtitle languages apply to an item.
/// </summary>
public static class ItemTrackPreferences
{
    /// <summary>
    /// Gets whether a user can set default languages for an item: a series, a season or a movie.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <returns><c>true</c> if the item can have a preference.</returns>
    public static bool SupportsPreference(BaseItem item)
        => item is Series or Season or Movie;

    /// <summary>
    /// Gets the items whose preferences apply to an item, from the one that comes first to the one that comes last:
    /// for an episode its season and then its series, for a season itself and then its series, for a movie itself.
    /// </summary>
    /// <param name="item">The item being played or looked at.</param>
    /// <returns>The item ids, in order of precedence.</returns>
    public static IReadOnlyList<Guid> GetPreferenceItemIds(BaseItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        var ids = new List<Guid>(2);
        void Add(Guid id)
        {
            if (!id.Equals(Guid.Empty) && !ids.Contains(id))
            {
                ids.Add(id);
            }
        }

        switch (item)
        {
            case Episode episode:
                // The ids stored on the episode save looking up its parents
                Add(episode.SeasonId.Equals(Guid.Empty) ? episode.FindSeasonId() : episode.SeasonId);
                Add(episode.SeriesId.Equals(Guid.Empty) ? episode.FindSeriesId() : episode.SeriesId);
                break;
            case Season season:
                Add(season.Id);
                Add(season.SeriesId.Equals(Guid.Empty) ? season.FindSeriesId() : season.SeriesId);
                break;
            case Series or Movie:
                Add(item.Id);
                break;
        }

        return ids;
    }

    /// <summary>
    /// Combines preferences, language by language: each comes from the first preference that sets it.
    /// </summary>
    /// <param name="preferences">The preferences, in order of precedence. Missing ones are skipped.</param>
    /// <returns>The combined preference, or null when none of them sets anything.</returns>
    public static ItemTrackPreferenceDto? Combine(IEnumerable<ItemTrackPreferenceDto?> preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);

        string? audioLanguage = null;
        string? subtitleLanguage = null;
        bool? disableSubtitles = null;

        foreach (var preference in preferences)
        {
            if (preference is null)
            {
                continue;
            }

            if (audioLanguage is null && !string.IsNullOrWhiteSpace(preference.AudioLanguage))
            {
                audioLanguage = preference.AudioLanguage;
            }

            if (disableSubtitles is null)
            {
                if (preference.DisableSubtitles)
                {
                    disableSubtitles = true;
                }
                else if (!string.IsNullOrWhiteSpace(preference.SubtitleLanguage))
                {
                    disableSubtitles = false;
                    subtitleLanguage = preference.SubtitleLanguage;
                }
            }
        }

        var combined = new ItemTrackPreferenceDto
        {
            AudioLanguage = audioLanguage,
            SubtitleLanguage = subtitleLanguage,
            DisableSubtitles = disableSubtitles == true
        };

        return combined.IsEmpty ? null : combined;
    }
}
