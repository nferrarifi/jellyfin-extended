using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Jellyfin.Api.Helpers;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Persistence;
using MediaBrowser.Model.Dto;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Api.Controllers;

/// <summary>
/// The users' default audio and subtitle languages for series, seasons and movies.
/// </summary>
[Route("Items/{itemId}/TrackPreferences")]
[Authorize]
[Tags("Library")]
public class TrackPreferencesController : BaseJellyfinApiController
{
    private readonly IUserManager _userManager;
    private readonly ILibraryManager _libraryManager;
    private readonly IUserDataManager _userDataManager;
    private readonly IItemTrackPreferenceRepository _preferenceRepository;

    /// <summary>
    /// Initializes a new instance of the <see cref="TrackPreferencesController"/> class.
    /// </summary>
    /// <param name="userManager">Instance of the <see cref="IUserManager"/> interface.</param>
    /// <param name="libraryManager">Instance of the <see cref="ILibraryManager"/> interface.</param>
    /// <param name="userDataManager">Instance of the <see cref="IUserDataManager"/> interface.</param>
    /// <param name="preferenceRepository">Instance of the <see cref="IItemTrackPreferenceRepository"/> interface.</param>
    public TrackPreferencesController(
        IUserManager userManager,
        ILibraryManager libraryManager,
        IUserDataManager userDataManager,
        IItemTrackPreferenceRepository preferenceRepository)
    {
        _userManager = userManager;
        _libraryManager = libraryManager;
        _userDataManager = userDataManager;
        _preferenceRepository = preferenceRepository;
    }

    /// <summary>
    /// Gets a user's default audio and subtitle languages for a series, a season or a movie.
    /// </summary>
    /// <param name="itemId">The item id.</param>
    /// <param name="userId">Optional. The user id. Defaults to the signed-in user.</param>
    /// <response code="200">The item's own preference, which sets nothing when the user has not made one.</response>
    /// <response code="400">The item is not a series, a season or a movie.</response>
    /// <response code="404">The user or the item was not found.</response>
    /// <returns>The preference.</returns>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<ItemTrackPreferenceDto> GetTrackPreference(
        [FromRoute, Required] Guid itemId,
        [FromQuery] Guid? userId)
    {
        var lookup = FindUserAndItem(itemId, userId, out var user, out var item);
        if (lookup is not null)
        {
            return lookup;
        }

        return _preferenceRepository.GetPreference(user!.Id, item!.Id) ?? new ItemTrackPreferenceDto();
    }

    /// <summary>
    /// Sets a user's default audio and subtitle languages for a series, a season or a movie.
    /// </summary>
    /// <remarks>
    /// The tracks the user last picked while playing the item's videos are forgotten for the languages that are set,
    /// so that the new choice applies to them too. A preference that sets nothing removes the item's preference.
    /// </remarks>
    /// <param name="itemId">The item id.</param>
    /// <param name="preference">The preference.</param>
    /// <param name="userId">Optional. The user id. Defaults to the signed-in user.</param>
    /// <response code="204">Preference saved.</response>
    /// <response code="400">The item is not a series, a season or a movie.</response>
    /// <response code="404">The user or the item was not found.</response>
    /// <returns>A <see cref="NoContentResult"/>.</returns>
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult SetTrackPreference(
        [FromRoute, Required] Guid itemId,
        [FromBody, Required] ItemTrackPreferenceDto preference,
        [FromQuery] Guid? userId)
    {
        var lookup = FindUserAndItem(itemId, userId, out var user, out var item);
        if (lookup is not null)
        {
            return lookup;
        }

        _preferenceRepository.SavePreference(user!.Id, item!.Id, preference);

        var resetAudio = !string.IsNullOrWhiteSpace(preference.AudioLanguage);
        var resetSubtitles = preference.DisableSubtitles || !string.IsNullOrWhiteSpace(preference.SubtitleLanguage);
        if (resetAudio || resetSubtitles)
        {
            foreach (var video in GetVideos(user, item))
            {
                _userDataManager.ResetPlaybackStreamSelections(user, video, resetAudio, resetSubtitles);
            }
        }

        return NoContent();
    }

    /// <summary>
    /// Removes a user's default audio and subtitle languages for a series, a season or a movie.
    /// </summary>
    /// <param name="itemId">The item id.</param>
    /// <param name="userId">Optional. The user id. Defaults to the signed-in user.</param>
    /// <response code="204">Preference removed.</response>
    /// <response code="400">The item is not a series, a season or a movie.</response>
    /// <response code="404">The user or the item was not found.</response>
    /// <returns>A <see cref="NoContentResult"/>.</returns>
    [HttpDelete]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult DeleteTrackPreference(
        [FromRoute, Required] Guid itemId,
        [FromQuery] Guid? userId)
    {
        var lookup = FindUserAndItem(itemId, userId, out var user, out var item);
        if (lookup is not null)
        {
            return lookup;
        }

        _preferenceRepository.DeletePreference(user!.Id, item!.Id);
        return NoContent();
    }

    private ActionResult? FindUserAndItem(Guid itemId, Guid? userId, out User? user, out BaseItem? item)
    {
        item = null;
        user = _userManager.GetUserById(RequestHelpers.GetUserId(User, userId));
        if (user is null)
        {
            return NotFound();
        }

        item = _libraryManager.GetItemById<BaseItem>(itemId, user);
        if (item is null)
        {
            return NotFound();
        }

        return ItemTrackPreferences.SupportsPreference(item)
            ? null
            : BadRequest("Default tracks can only be set for a series, a season or a movie.");
    }

    private IReadOnlyList<BaseItem> GetVideos(User user, BaseItem item)
    {
        if (item is Video)
        {
            return [item];
        }

        return _libraryManager.GetItemList(new InternalItemsQuery(user)
        {
            AncestorIds = [item.Id],
            IncludeItemTypes = [BaseItemKind.Episode],
            IsVirtualItem = false
        });
    }
}
