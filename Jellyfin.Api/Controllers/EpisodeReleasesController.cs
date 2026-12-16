using System;
using System.ComponentModel.DataAnnotations;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Api.Helpers;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Api.Controllers;

/// <summary>
/// Checks series for episodes released since they were last scanned.
/// </summary>
[Route("Shows")]
[Authorize]
[Tags("TvShows")]
public class EpisodeReleasesController : BaseJellyfinApiController
{
    private readonly IUserManager _userManager;
    private readonly ILibraryManager _libraryManager;
    private readonly IEpisodeReleaseChecker _releaseChecker;

    /// <summary>
    /// Initializes a new instance of the <see cref="EpisodeReleasesController"/> class.
    /// </summary>
    /// <param name="userManager">Instance of the <see cref="IUserManager"/> interface.</param>
    /// <param name="libraryManager">Instance of the <see cref="ILibraryManager"/> interface.</param>
    /// <param name="releaseChecker">Instance of the <see cref="IEpisodeReleaseChecker"/> interface.</param>
    public EpisodeReleasesController(
        IUserManager userManager,
        ILibraryManager libraryManager,
        IEpisodeReleaseChecker releaseChecker)
    {
        _userManager = userManager;
        _libraryManager = libraryManager;
        _releaseChecker = releaseChecker;
    }

    /// <summary>
    /// Checks a series for episodes released since it was last scanned.
    /// </summary>
    /// <remarks>
    /// The series' folder is scanned for new episode files, and placeholders are added for released episodes that
    /// have none. A series is checked at most once every few minutes; other requests in that time are skipped,
    /// as are requests made while a library scan runs. The check runs in the background and the response waits for
    /// its outcome; a request made while one runs waits for that one. Closing the request does not stop the check.
    /// </remarks>
    /// <param name="itemId">The id of the series, or of one of its seasons or episodes.</param>
    /// <param name="userId">Optional. The user id. Defaults to the signed-in user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <response code="200">The outcome of the check.</response>
    /// <response code="400">The item is not a series, a season or an episode.</response>
    /// <response code="404">The user or the item was not found.</response>
    /// <returns>Whether the check ran, and whether it changed the series' seasons or episodes.</returns>
    [HttpPost("{itemId}/ReleaseCheck")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EpisodeReleaseCheckDto>> CheckReleases(
        [FromRoute, Required] Guid itemId,
        [FromQuery] Guid? userId,
        CancellationToken cancellationToken)
    {
        var user = _userManager.GetUserById(RequestHelpers.GetUserId(User, userId));
        if (user is null)
        {
            return NotFound();
        }

        var item = _libraryManager.GetItemById<BaseItem>(itemId, user);
        if (item is null)
        {
            return NotFound();
        }

        var series = item switch
        {
            Series s => s,
            Season season => season.Series,
            Episode episode => episode.Series,
            _ => null
        };

        if (series is null)
        {
            return BadRequest("Releases can only be checked for a series, a season or an episode.");
        }

        var result = await _releaseChecker.CheckAsync(series, cancellationToken).ConfigureAwait(false);
        return new EpisodeReleaseCheckDto { Result = result };
    }
}
