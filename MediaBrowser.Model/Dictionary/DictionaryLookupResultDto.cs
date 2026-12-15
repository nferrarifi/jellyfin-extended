using System;
using System.Collections.Generic;

namespace MediaBrowser.Model.Dictionary;

/// <summary>
/// The words found in a text, at each place where one starts.
/// </summary>
public class DictionaryLookupResultDto
{
    /// <summary>
    /// Gets or sets whether the dictionary could be used. Nothing is found unless it is <see cref="DictionaryStatus.Ready"/>.
    /// </summary>
    public DictionaryStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the places in the text where words start, in order.
    /// </summary>
    public IReadOnlyList<DictionaryMatchDto> Matches { get; set; } = Array.Empty<DictionaryMatchDto>();

    /// <summary>
    /// Gets or sets the entries of the words found, each once.
    /// </summary>
    public IReadOnlyList<DictionaryEntryDto> Entries { get; set; } = Array.Empty<DictionaryEntryDto>();
}
