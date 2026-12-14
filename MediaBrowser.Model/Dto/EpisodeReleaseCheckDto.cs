namespace MediaBrowser.Model.Dto;

/// <summary>
/// The answer to a request to check a series for newly released episodes.
/// </summary>
public class EpisodeReleaseCheckDto
{
    /// <summary>
    /// Gets or sets the outcome of the check.
    /// </summary>
    public EpisodeReleaseCheckResult Result { get; set; }
}
