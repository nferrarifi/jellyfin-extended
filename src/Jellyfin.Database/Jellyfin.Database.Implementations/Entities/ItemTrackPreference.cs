using System;

namespace Jellyfin.Database.Implementations.Entities;

/// <summary>
/// A user's choice of the audio and subtitle languages to play by default for a series, a season or a movie.
/// </summary>
public class ItemTrackPreference
{
    /// <summary>
    /// Gets or Sets the id of the user the preference belongs to.
    /// </summary>
    public Guid UserId { get; set; }

    /// <summary>
    /// Gets or Sets the user the preference belongs to.
    /// </summary>
    public User? User { get; set; }

    /// <summary>
    /// Gets or Sets the id of the series, season or movie.
    /// </summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// Gets or Sets the series, season or movie.
    /// </summary>
    public BaseItemEntity? Item { get; set; }

    /// <summary>
    /// Gets or Sets the language of the audio track to play, or null to leave it to the next preference.
    /// </summary>
    public string? AudioLanguage { get; set; }

    /// <summary>
    /// Gets or Sets the language of the subtitle track to show, or null to leave it to the next preference.
    /// </summary>
    public string? SubtitleLanguage { get; set; }

    /// <summary>
    /// Gets or Sets a value indicating whether subtitles are turned off. It takes the place of <see cref="SubtitleLanguage"/>.
    /// </summary>
    public bool DisableSubtitles { get; set; }
}
