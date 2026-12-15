using System;
using System.Collections.Generic;

namespace MediaBrowser.Model.Dictionary;

/// <summary>
/// The words that start at a place in a text.
/// </summary>
public class DictionaryMatchDto
{
    /// <summary>
    /// Gets or sets the place in the text, as an index of a UTF-16 character.
    /// </summary>
    public int Offset { get; set; }

    /// <summary>
    /// Gets or sets how many characters the longest word covers.
    /// </summary>
    public int Length { get; set; }

    /// <summary>
    /// Gets or sets the words, the longest and most common first.
    /// </summary>
    public IReadOnlyList<DictionaryWordMatchDto> Words { get; set; } = Array.Empty<DictionaryWordMatchDto>();
}
