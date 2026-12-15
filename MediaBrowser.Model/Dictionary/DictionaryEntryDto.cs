using System;
using System.Collections.Generic;

namespace MediaBrowser.Model.Dictionary;

/// <summary>
/// A word of a dictionary: how it is written, how it is read and what it means.
/// </summary>
public class DictionaryEntryDto
{
    /// <summary>
    /// Gets or sets the id of the entry in the dictionary.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the word is a common one.
    /// </summary>
    public bool IsCommon { get; set; }

    /// <summary>
    /// Gets or sets the ways the word is written with kanji. Empty for words written only in kana.
    /// </summary>
    public IReadOnlyList<DictionaryKanjiDto> Kanji { get; set; } = Array.Empty<DictionaryKanjiDto>();

    /// <summary>
    /// Gets or sets the ways the word is read, in kana.
    /// </summary>
    public IReadOnlyList<DictionaryReadingDto> Readings { get; set; } = Array.Empty<DictionaryReadingDto>();

    /// <summary>
    /// Gets or sets the meanings of the word.
    /// </summary>
    public IReadOnlyList<DictionarySenseDto> Senses { get; set; } = Array.Empty<DictionarySenseDto>();
}
