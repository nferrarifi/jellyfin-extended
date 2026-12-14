namespace MediaBrowser.Model.Dto;

/// <summary>
/// The outcome of checking a series for episodes released since its last scan.
/// </summary>
public enum EpisodeReleaseCheckResult
{
    /// <summary>
    /// The series was not checked: it was checked a short while ago, a check or a library scan is running,
    /// or its folder cannot be reached.
    /// </summary>
    Skipped = 0,

    /// <summary>
    /// The series was checked and its seasons and episodes are as they were.
    /// </summary>
    Unchanged = 1,

    /// <summary>
    /// The series was checked and seasons or episodes were added, removed or changed.
    /// </summary>
    Changed = 2
}
