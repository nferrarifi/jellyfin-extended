using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.Globalization;
using MediaBrowser.Controller.Dictionary;
using MediaBrowser.Model.Dictionary;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Api.Controllers;

/// <summary>
/// The Japanese to English dictionary, for reading subtitles.
/// </summary>
[Route("Dictionary/Japanese")]
[Authorize]
[Tags("Dictionary")]
public class DictionaryController : BaseJellyfinApiController
{
    /// <summary>
    /// The longest text that can be looked up at once, such as a long line of subtitles.
    /// </summary>
    public const int MaxTextLength = 500;

    private readonly IJapaneseDictionary _dictionary;

    /// <summary>
    /// Initializes a new instance of the <see cref="DictionaryController"/> class.
    /// </summary>
    /// <param name="dictionary">Instance of the <see cref="IJapaneseDictionary"/> interface.</param>
    public DictionaryController(IJapaneseDictionary dictionary)
    {
        _dictionary = dictionary;
    }

    /// <summary>
    /// Gets what the dictionary is and whether it can be used.
    /// </summary>
    /// <remarks>
    /// The dictionary is prepared after the server starts, which takes a little while the first time.
    /// The attribution has to be shown with what the dictionary finds.
    /// </remarks>
    /// <response code="200">The dictionary's information.</response>
    /// <returns>The information.</returns>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<DictionaryInfoDto> GetDictionaryInfo() => _dictionary.GetInfo();

    /// <summary>
    /// Finds the words in a text, such as a line of subtitles, at each place where one starts.
    /// </summary>
    /// <remarks>
    /// Conjugated verbs and adjectives are found too, with their dictionary form and how they were conjugated.
    /// Looking up a whole line at once lets a client show the word under the pointer without asking again.
    /// While the dictionary is not ready, nothing is found and the status says why.
    /// The time the lookup took is in the Server-Timing header.
    /// </remarks>
    /// <param name="text">The text, of at most 500 characters.</param>
    /// <response code="200">The words found.</response>
    /// <response code="400">The text is too long.</response>
    /// <returns>The words, at each place where one starts, and their entries.</returns>
    [HttpGet("Lookup")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult<DictionaryLookupResultDto> Lookup([FromQuery, Required] string text)
    {
        if (text.Length > MaxTextLength)
        {
            return BadRequest($"The text can be at most {MaxTextLength} characters long.");
        }

        var start = Stopwatch.GetTimestamp();
        var result = _dictionary.Lookup(text);
        var milliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        Response.Headers.Append("Server-Timing", string.Create(CultureInfo.InvariantCulture, $"dictionary;dur={milliseconds:F1}"));

        return result;
    }
}
