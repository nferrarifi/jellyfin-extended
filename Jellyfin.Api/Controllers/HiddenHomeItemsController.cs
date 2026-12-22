using System;
using System.ComponentModel.DataAnnotations;
using Jellyfin.Api.Helpers;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Api.Controllers;

/// <summary>
/// Removes items from a user's Continue Watching and Next Up lists, and puts them back.
/// </summary>
/// <remarks>
/// <para>A removed item is left out of its list until the user starts or finishes watching it again, which puts it
/// back. Other items, such as the other episodes of the same series, are not affected, and the removed item's playback
/// position is kept.</para>
/// <para>The Continue Watching list is <c>UserItems/Resume</c>. The Next Up list is <c>Shows/NextUp</c>, where a series
/// whose next episode was removed is left out, until its next episode is another one. Asking for the next episode of a
/// single series still returns it.</para>
/// </remarks>
[Route("UserItems/{itemId}")]
[Authorize]
[Tags("UserData")]
public class HiddenHomeItemsController : BaseJellyfinApiController
{
    private readonly IUserManager _userManager;
    private readonly ILibraryManager _libraryManager;
    private readonly IHiddenHomeItemRepository _hidden;

    /// <summary>
    /// Initializes a new instance of the <see cref="HiddenHomeItemsController"/> class.
    /// </summary>
    /// <param name="userManager">Instance of the <see cref="IUserManager"/> interface.</param>
    /// <param name="libraryManager">Instance of the <see cref="ILibraryManager"/> interface.</param>
    /// <param name="hidden">Instance of the <see cref="IHiddenHomeItemRepository"/> interface.</param>
    public HiddenHomeItemsController(
        IUserManager userManager,
        ILibraryManager libraryManager,
        IHiddenHomeItemRepository hidden)
    {
        _userManager = userManager;
        _libraryManager = libraryManager;
        _hidden = hidden;
    }

    /// <summary>
    /// Removes an item from the user's Continue Watching list.
    /// </summary>
    /// <param name="itemId">The item id, as the list shows it.</param>
    /// <param name="userId">Optional. The user id. Defaults to the signed-in user.</param>
    /// <response code="204">The item was removed from the list, or already was.</response>
    /// <response code="400">The item is a folder, such as a series or a season, which the list does not show.</response>
    /// <response code="403">The signed-in user may not change this user's list.</response>
    /// <response code="404">The user or the item was not found.</response>
    /// <returns>A <see cref="NoContentResult"/>.</returns>
    [HttpPost("ContinueWatching")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult HideFromContinueWatching(
        [FromRoute, Required] Guid itemId,
        [FromQuery] Guid? userId)
        => Hide(itemId, userId, HomeListKind.ContinueWatching);

    /// <summary>
    /// Puts an item back in the user's Continue Watching list.
    /// </summary>
    /// <param name="itemId">The item id.</param>
    /// <param name="userId">Optional. The user id. Defaults to the signed-in user.</param>
    /// <response code="204">The item is in the list again, or was never removed.</response>
    /// <response code="403">The signed-in user may not change this user's list.</response>
    /// <response code="404">The user was not found.</response>
    /// <returns>A <see cref="NoContentResult"/>.</returns>
    [HttpDelete("ContinueWatching")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult ShowInContinueWatching(
        [FromRoute, Required] Guid itemId,
        [FromQuery] Guid? userId)
        => Show(itemId, userId, HomeListKind.ContinueWatching);

    /// <summary>
    /// Removes an episode from the user's Next Up list.
    /// </summary>
    /// <param name="itemId">The episode id, as the list shows it.</param>
    /// <param name="userId">Optional. The user id. Defaults to the signed-in user.</param>
    /// <response code="204">The episode was removed from the list, or already was.</response>
    /// <response code="400">The item is not an episode.</response>
    /// <response code="403">The signed-in user may not change this user's list.</response>
    /// <response code="404">The user or the item was not found.</response>
    /// <returns>A <see cref="NoContentResult"/>.</returns>
    [HttpPost("NextUp")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult HideFromNextUp(
        [FromRoute, Required] Guid itemId,
        [FromQuery] Guid? userId)
        => Hide(itemId, userId, HomeListKind.NextUp);

    /// <summary>
    /// Puts an episode back in the user's Next Up list.
    /// </summary>
    /// <param name="itemId">The episode id.</param>
    /// <param name="userId">Optional. The user id. Defaults to the signed-in user.</param>
    /// <response code="204">The episode is in the list again, or was never removed.</response>
    /// <response code="403">The signed-in user may not change this user's list.</response>
    /// <response code="404">The user was not found.</response>
    /// <returns>A <see cref="NoContentResult"/>.</returns>
    [HttpDelete("NextUp")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult ShowInNextUp(
        [FromRoute, Required] Guid itemId,
        [FromQuery] Guid? userId)
        => Show(itemId, userId, HomeListKind.NextUp);

    private ActionResult Hide(Guid itemId, Guid? userId, HomeListKind list)
    {
        var lookup = FindUser(userId, out var user);
        if (lookup is not null)
        {
            return lookup;
        }

        var item = _libraryManager.GetItemById<BaseItem>(itemId, user!);
        if (item is null)
        {
            return NotFound();
        }

        if (list == HomeListKind.NextUp && item is not Episode)
        {
            return BadRequest("Only an episode can be removed from Next Up.");
        }

        if (item.IsFolder)
        {
            return BadRequest("Only an episode, a movie or another playable item can be removed from the list.");
        }

        _hidden.Hide(user!.Id, itemId, list);
        return NoContent();
    }

    private ActionResult Show(Guid itemId, Guid? userId, HomeListKind list)
    {
        var lookup = FindUser(userId, out var user);
        if (lookup is not null)
        {
            return lookup;
        }

        _hidden.Unhide(user!.Id, itemId, list);
        return NoContent();
    }

    private ActionResult? FindUser(Guid? userId, out User? user)
    {
        user = _userManager.GetUserById(RequestHelpers.GetUserId(User, userId));
        if (user is null)
        {
            return NotFound();
        }

        return RequestHelpers.AssertCanUpdateUser(User, user, true)
            ? null
            : StatusCode(StatusCodes.Status403Forbidden, "User is not allowed to change this user's lists.");
    }
}
