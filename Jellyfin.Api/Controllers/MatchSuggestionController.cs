using System;
using System.ComponentModel.DataAnnotations;
using MediaBrowser.Common.Api;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Persistence;
using MediaBrowser.Model.Dto;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Api.Controllers;

/// <summary>
/// The marks on series and movies whose match to the catalog was ambiguous.
/// </summary>
/// <remarks>
/// A mark is removed by dismissing it, which confirms the match, or by identifying the item again, which changes it.
/// Identifying uses <c>POST Items/RemoteSearch/Apply/{itemId}</c> with one of the mark's candidates.
/// </remarks>
[Route("Items/{itemId}/MatchSuggestion")]
[Authorize(Policy = Policies.RequiresElevation)]
[Tags("ItemLookup")]
public class MatchSuggestionController : BaseJellyfinApiController
{
    private readonly ILibraryManager _libraryManager;
    private readonly IItemMatchSuggestionRepository _suggestions;

    /// <summary>
    /// Initializes a new instance of the <see cref="MatchSuggestionController"/> class.
    /// </summary>
    /// <param name="libraryManager">Instance of the <see cref="ILibraryManager"/> interface.</param>
    /// <param name="suggestions">Instance of the <see cref="IItemMatchSuggestionRepository"/> interface.</param>
    public MatchSuggestionController(ILibraryManager libraryManager, IItemMatchSuggestionRepository suggestions)
    {
        _libraryManager = libraryManager;
        _suggestions = suggestions;
    }

    /// <summary>
    /// Gets the mark on a series or a movie whose match was ambiguous.
    /// </summary>
    /// <param name="itemId">The item id.</param>
    /// <response code="200">The mark, with the candidates to choose from.</response>
    /// <response code="404">The item was not found, or it has no mark.</response>
    /// <returns>The mark.</returns>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<MatchSuggestionDto> GetMatchSuggestion([FromRoute, Required] Guid itemId)
    {
        if (_libraryManager.GetItemById(itemId) is null)
        {
            return NotFound();
        }

        var suggestion = _suggestions.Get(itemId);
        return suggestion is null ? NotFound() : suggestion;
    }

    /// <summary>
    /// Dismisses the mark on a series or a movie, confirming that its match is the right one.
    /// </summary>
    /// <param name="itemId">The item id.</param>
    /// <response code="204">The mark was dismissed, or there was none.</response>
    /// <response code="404">The item was not found.</response>
    /// <returns>An <see cref="NoContentResult"/>.</returns>
    [HttpDelete]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult DismissMatchSuggestion([FromRoute, Required] Guid itemId)
    {
        if (_libraryManager.GetItemById(itemId) is null)
        {
            return NotFound();
        }

        _suggestions.Dismiss(itemId);
        return NoContent();
    }
}
