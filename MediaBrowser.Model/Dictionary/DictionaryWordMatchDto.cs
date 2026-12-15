using System;
using System.Collections.Generic;

namespace MediaBrowser.Model.Dictionary;

/// <summary>
/// A word found at a place in a text.
/// </summary>
public class DictionaryWordMatchDto
{
    /// <summary>
    /// Gets or sets the id of the word's entry, in <see cref="DictionaryLookupResultDto.Entries"/>.
    /// </summary>
    public long EntryId { get; set; }

    /// <summary>
    /// Gets or sets how many characters of the text are the word.
    /// </summary>
    public int Length { get; set; }

    /// <summary>
    /// Gets or sets the word as it is in the dictionary, such as 食べる for 食べました.
    /// </summary>
    public string DictionaryForm { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets how the word was conjugated, from its dictionary form outwards. Empty when it was not.
    /// </summary>
    public IReadOnlyList<InflectionReason> Inflections { get; set; } = Array.Empty<InflectionReason>();
}
