using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Api.Extensions;
using MediaBrowser.Common.Api;
using MediaBrowser.Controller.Assistant;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Assistant;
using MediaBrowser.Model.Querying;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Api.Controllers;

/// <summary>
/// The language assistant: a Gemini model that answers questions about what is said in a video, such as a subtitle
/// line's translation. Each administrator has one saved conversation per video, which can be picked up again later.
/// </summary>
[Route("Assistant")]
[Authorize(Policy = Policies.RequiresElevation)]
[Tags("Assistant")]
public class AssistantController : BaseJellyfinApiController
{
    private readonly ILanguageAssistant _assistant;
    private readonly ILibraryManager _libraryManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="AssistantController"/> class.
    /// </summary>
    /// <param name="assistant">Instance of the <see cref="ILanguageAssistant"/> interface.</param>
    /// <param name="libraryManager">Instance of the <see cref="ILibraryManager"/> interface.</param>
    public AssistantController(ILanguageAssistant assistant, ILibraryManager libraryManager)
    {
        _assistant = assistant;
        _libraryManager = libraryManager;
    }

    /// <summary>
    /// Gets the assistant's settings. The API key itself is never sent back.
    /// </summary>
    /// <response code="200">The settings were sent.</response>
    /// <returns>The settings.</returns>
    [HttpGet("Settings")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<AssistantSettingsDto> GetSettings() => _assistant.GetSettings();

    /// <summary>
    /// Changes the assistant's settings. Values that are not sent are kept.
    /// </summary>
    /// <param name="update">The changes.</param>
    /// <response code="200">The settings were saved.</response>
    /// <returns>The settings, as they are now.</returns>
    [HttpPost("Settings")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<AssistantSettingsDto> UpdateSettings([FromBody, Required] AssistantSettingsUpdateDto update)
        => _assistant.UpdateSettings(update);

    /// <summary>
    /// Lists the Gemini models the saved API key can chat with, to choose the one that answers.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <response code="200">The models were listed.</response>
    /// <response code="429">The API key has used up its quota, or is being used too often.</response>
    /// <response code="502">Gemini refused the request, such as for a wrong API key, or failed.</response>
    /// <response code="503">No API key is saved.</response>
    /// <response code="504">Gemini took too long to answer.</response>
    /// <returns>The models Gemini offers.</returns>
    [HttpGet("Models")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    [ProducesResponseType(StatusCodes.Status504GatewayTimeout)]
    public async Task<ActionResult<IReadOnlyList<AssistantModelDto>>> GetModels(CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _assistant.GetModelsAsync(cancellationToken).ConfigureAwait(false));
        }
        catch (AssistantException ex)
        {
            return Problem(detail: ex.Message, statusCode: GetStatusCode(ex.Kind), title: ex.Kind.ToString());
        }
    }

    /// <summary>
    /// Lists the signed-in user's conversations, the most recently changed first, without their messages.
    /// </summary>
    /// <param name="itemId">Optional. Only the conversation about this video.</param>
    /// <param name="seasonId">Optional. Only the conversations about this season's episodes.</param>
    /// <param name="seriesId">Optional. Only the conversations about this series' episodes.</param>
    /// <param name="startIndex">Optional. How many conversations to skip.</param>
    /// <param name="limit">Optional. The most conversations to list.</param>
    /// <response code="200">The conversations were listed.</response>
    /// <returns>The conversations.</returns>
    [HttpGet("Conversations")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<QueryResult<AssistantConversationDto>> GetConversations(
        [FromQuery] Guid? itemId,
        [FromQuery] Guid? seasonId,
        [FromQuery] Guid? seriesId,
        [FromQuery] int? startIndex,
        [FromQuery] int? limit)
        => _assistant.GetConversations(User.GetUserId(), new AssistantConversationQuery
        {
            ItemId = itemId,
            SeasonId = seasonId,
            SeriesId = seriesId,
            StartIndex = startIndex,
            Limit = limit
        });

    /// <summary>
    /// Deletes the signed-in user's conversations about a video, or about the episodes of a season or a series.
    /// </summary>
    /// <param name="itemId">Optional. The conversation about this video.</param>
    /// <param name="seasonId">Optional. The conversations about this season's episodes.</param>
    /// <param name="seriesId">Optional. The conversations about this series' episodes.</param>
    /// <response code="200">The conversations were deleted.</response>
    /// <response code="400">No video, season or series was given.</response>
    /// <returns>How many conversations were deleted.</returns>
    [HttpDelete("Conversations")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult<AssistantDeleteResultDto> DeleteConversations(
        [FromQuery] Guid? itemId,
        [FromQuery] Guid? seasonId,
        [FromQuery] Guid? seriesId)
    {
        if (itemId is null && seasonId is null && seriesId is null)
        {
            return BadRequest("Give a video, a season or a series whose conversations to delete.");
        }

        var deleted = _assistant.DeleteConversations(User.GetUserId(), new AssistantConversationQuery
        {
            ItemId = itemId,
            SeasonId = seasonId,
            SeriesId = seriesId
        });
        return new AssistantDeleteResultDto { DeletedCount = deleted };
    }

    /// <summary>
    /// Gets the signed-in user's conversation about a video, with its messages, oldest first.
    /// </summary>
    /// <param name="itemId">The video.</param>
    /// <response code="200">The conversation was found.</response>
    /// <response code="404">There is no conversation about the video.</response>
    /// <returns>The conversation.</returns>
    [HttpGet("Conversations/{itemId}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<AssistantConversationDto> GetConversation([FromRoute, Required] Guid itemId)
    {
        var conversation = _assistant.GetConversation(User.GetUserId(), itemId);
        return conversation is null ? NotFound() : conversation;
    }

    /// <summary>
    /// Saves the signed-in user's conversation about a video: starts it when there is none, and sets its name when
    /// one is sent.
    /// </summary>
    /// <param name="itemId">The video.</param>
    /// <param name="update">Optional. The conversation's name. Empty removes it.</param>
    /// <response code="200">The conversation was already there.</response>
    /// <response code="201">The conversation was started.</response>
    /// <response code="400">The item is not a video, or the name is too long.</response>
    /// <response code="404">The video was not found.</response>
    /// <returns>The conversation, without its messages.</returns>
    [HttpPost("Conversations/{itemId}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<AssistantConversationDto> SaveConversation(
        [FromRoute, Required] Guid itemId,
        [FromBody] AssistantConversationUpdateDto? update)
    {
        var item = _libraryManager.GetItemById(itemId);
        if (item is null)
        {
            return NotFound();
        }

        try
        {
            var userId = User.GetUserId();
            var (conversation, isNew) = _assistant.CreateConversation(userId, item, update?.Title);
            if (!isNew && update?.Title is not null)
            {
                conversation = _assistant.UpdateConversation(userId, itemId, update) ?? conversation;
            }

            return isNew ?
                CreatedAtAction(nameof(GetConversation), new { itemId }, conversation) :
                conversation;
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    /// <summary>
    /// Deletes the signed-in user's conversation about a video, with its messages.
    /// </summary>
    /// <param name="itemId">The video.</param>
    /// <response code="204">The conversation was deleted.</response>
    /// <response code="404">There is no conversation about the video.</response>
    /// <returns>Nothing.</returns>
    [HttpDelete("Conversations/{itemId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult DeleteConversation([FromRoute, Required] Guid itemId)
        => _assistant.DeleteConversation(User.GetUserId(), itemId) ? NoContent() : NotFound();

    /// <summary>
    /// Asks the assistant a question in the signed-in user's conversation about a video, starting it when there is
    /// none. The assistant is told the series, season and episode, and the subtitle line asked about with the two
    /// lines before and after it. The question and the answer are saved together once the answer has come; when
    /// there is no answer, nothing is saved.
    /// </summary>
    /// <param name="itemId">The video.</param>
    /// <param name="message">The question, and the subtitle line it is about, if any.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <response code="200">The answer came, and both were saved.</response>
    /// <response code="400">The question is empty or too long, or the item is not a video.</response>
    /// <response code="404">The video was not found.</response>
    /// <response code="422">Gemini would not answer this question.</response>
    /// <response code="429">The API key has used up its quota, or is being used too often.</response>
    /// <response code="502">Gemini refused the request, such as for a wrong API key, or failed.</response>
    /// <response code="503">The assistant is turned off, or has no API key.</response>
    /// <response code="504">Gemini took too long to answer.</response>
    /// <returns>The question and the answer.</returns>
    [HttpPost("Conversations/{itemId}/Messages")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    [ProducesResponseType(StatusCodes.Status504GatewayTimeout)]
    public async Task<ActionResult<AssistantReplyDto>> SendMessage(
        [FromRoute, Required] Guid itemId,
        [FromBody, Required] AssistantSendMessageDto message,
        CancellationToken cancellationToken)
    {
        var item = _libraryManager.GetItemById(itemId);
        if (item is null)
        {
            return NotFound();
        }

        try
        {
            return await _assistant.SendMessageAsync(User.GetUserId(), item, message, cancellationToken).ConfigureAwait(false);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (AssistantException ex)
        {
            return Problem(detail: ex.Message, statusCode: GetStatusCode(ex.Kind), title: ex.Kind.ToString());
        }
    }

    /// <summary>
    /// Deletes a message of the signed-in user's conversation about a video.
    /// </summary>
    /// <param name="itemId">The video.</param>
    /// <param name="messageId">The message.</param>
    /// <response code="204">The message was deleted.</response>
    /// <response code="404">There is no such message.</response>
    /// <returns>Nothing.</returns>
    [HttpDelete("Conversations/{itemId}/Messages/{messageId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult DeleteMessage([FromRoute, Required] Guid itemId, [FromRoute, Required] long messageId)
        => _assistant.DeleteMessage(User.GetUserId(), itemId, messageId) ? NoContent() : NotFound();

    private static int GetStatusCode(AssistantErrorKind kind) => kind switch
    {
        AssistantErrorKind.NotConfigured => StatusCodes.Status503ServiceUnavailable,
        AssistantErrorKind.Rejected => StatusCodes.Status502BadGateway,
        AssistantErrorKind.QuotaExceeded => StatusCodes.Status429TooManyRequests,
        AssistantErrorKind.Blocked => StatusCodes.Status422UnprocessableEntity,
        _ => StatusCodes.Status504GatewayTimeout
    };
}
