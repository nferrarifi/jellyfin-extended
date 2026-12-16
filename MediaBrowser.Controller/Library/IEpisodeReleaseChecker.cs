using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Model.Dto;

namespace MediaBrowser.Controller.Library;

/// <summary>
/// Brings one series up to date without waiting for the next library scan: picks up new and removed episode
/// files, and adds placeholders for episodes released (or announced) since the series was last refreshed.
/// </summary>
public interface IEpisodeReleaseChecker
{
    /// <summary>
    /// Checks a series for released episodes, unless it was checked a short while ago or a library scan is running.
    /// The check runs in the background; when one is already running for the series, its outcome is awaited instead.
    /// </summary>
    /// <param name="series">The series.</param>
    /// <param name="cancellationToken">The cancellation token. It stops only the wait: the check itself goes on.</param>
    /// <returns>Whether the check ran, and whether it changed the series' seasons or episodes.</returns>
    Task<EpisodeReleaseCheckResult> CheckAsync(Series series, CancellationToken cancellationToken);
}
