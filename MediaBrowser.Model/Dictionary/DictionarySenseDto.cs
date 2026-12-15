using System;
using System.Collections.Generic;

namespace MediaBrowser.Model.Dictionary;

/// <summary>
/// One meaning of a word.
/// </summary>
public class DictionarySenseDto
{
    /// <summary>
    /// Gets or sets the parts of speech, as JMdict codes, such as <c>v1</c> for an ichidan verb or <c>n</c> for a noun.
    /// </summary>
    public IReadOnlyList<string> PartsOfSpeech { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Gets or sets the translations.
    /// </summary>
    public IReadOnlyList<string> Glosses { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Gets or sets other notes, as JMdict codes, such as <c>uk</c> for a word usually written in kana.
    /// </summary>
    public IReadOnlyList<string> Misc { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Gets or sets the fields the meaning is used in, as JMdict codes, such as <c>med</c> for medicine.
    /// </summary>
    public IReadOnlyList<string> Fields { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Gets or sets the dialects the meaning is used in, as JMdict codes, such as <c>ksb</c> for Kansai-ben.
    /// </summary>
    public IReadOnlyList<string> Dialects { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Gets or sets an explanation of the meaning, if any.
    /// </summary>
    public string? Info { get; set; }

    /// <summary>
    /// Gets or sets the ways of writing the word with kanji that this meaning is for. Empty when it is for all of them.
    /// </summary>
    public IReadOnlyList<string> AppliesToKanji { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Gets or sets the readings that this meaning is for. Empty when it is for all of them.
    /// </summary>
    public IReadOnlyList<string> AppliesToReadings { get; set; } = Array.Empty<string>();
}
