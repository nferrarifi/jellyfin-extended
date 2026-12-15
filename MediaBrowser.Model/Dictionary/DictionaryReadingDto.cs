using System;
using System.Collections.Generic;

namespace MediaBrowser.Model.Dictionary;

/// <summary>
/// A way a word is read, in kana.
/// </summary>
public class DictionaryReadingDto
{
    /// <summary>
    /// Gets or sets the text.
    /// </summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether this reading is a common one.
    /// </summary>
    public bool IsCommon { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this reading is not really a reading of the kanji, such as a
    /// foreign word written with kanji for their meaning.
    /// </summary>
    public bool IsNotKanjiReading { get; set; }

    /// <summary>
    /// Gets or sets the ways of writing the word with kanji that this reading is for. Empty when it is for all of them.
    /// </summary>
    public IReadOnlyList<string> AppliesToKanji { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Gets or sets notes on this reading, as JMdict codes, such as <c>ok</c> for an old reading.
    /// </summary>
    public IReadOnlyList<string> Info { get; set; } = Array.Empty<string>();
}
