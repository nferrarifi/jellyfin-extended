using System.Text.Json.Serialization;

namespace MediaBrowser.Model.Dto;

/// <summary>
/// A user's choice of the audio and subtitle languages to play by default for a series, a season or a movie.
/// </summary>
/// <remarks>
/// A season's choice comes before its series', which comes before the user's own settings. Each language
/// that is not set, or that an episode has no track in, is left to the next of those.
/// </remarks>
public class ItemTrackPreferenceDto
{
    /// <summary>
    /// Gets or sets the language of the audio track to play, as an ISO 639 code, or null when not set.
    /// </summary>
    public string? AudioLanguage { get; set; }

    /// <summary>
    /// Gets or sets the language of the subtitle track to show, as an ISO 639 code, or null when not set.
    /// </summary>
    public string? SubtitleLanguage { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether subtitles are turned off. It takes the place of <see cref="SubtitleLanguage"/>.
    /// </summary>
    public bool DisableSubtitles { get; set; }

    /// <summary>
    /// Gets a value indicating whether the preference sets nothing.
    /// </summary>
    [JsonIgnore]
    public bool IsEmpty => string.IsNullOrWhiteSpace(AudioLanguage) && string.IsNullOrWhiteSpace(SubtitleLanguage) && !DisableSubtitles;
}
