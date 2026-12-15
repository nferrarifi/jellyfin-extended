using System;
using System.Collections.Generic;

namespace MediaBrowser.Model.Dictionary;

/// <summary>
/// A way a word is written with kanji.
/// </summary>
public class DictionaryKanjiDto
{
    /// <summary>
    /// Gets or sets the text.
    /// </summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether this way of writing it is a common one.
    /// </summary>
    public bool IsCommon { get; set; }

    /// <summary>
    /// Gets or sets notes on this way of writing it, as JMdict codes, such as <c>rK</c> for rarely used kanji
    /// or <c>sK</c> for a form that is only searched for and not shown.
    /// </summary>
    public IReadOnlyList<string> Info { get; set; } = Array.Empty<string>();
}
