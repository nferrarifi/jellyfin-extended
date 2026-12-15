using System;

namespace Jellyfin.Dictionary.Japanese;

/// <summary>
/// The kinds of words that conjugate, as far as conjugation is concerned.
/// </summary>
[Flags]
internal enum WordTypes
{
    /// <summary>
    /// None.
    /// </summary>
    None = 0,

    /// <summary>
    /// Ichidan verbs, such as 食べる. Also the conjugated forms that conjugate like them, such as 食べられる.
    /// </summary>
    Ichidan = 1,

    /// <summary>
    /// Godan verbs, such as 書く.
    /// </summary>
    Godan = 2,

    /// <summary>
    /// The verb 来る.
    /// </summary>
    Kuru = 4,

    /// <summary>
    /// The verb する and verbs that include it, such as 愛する.
    /// </summary>
    Suru = 8,

    /// <summary>
    /// I-adjectives, such as 高い. Also the conjugated forms that conjugate like them, such as 食べない.
    /// </summary>
    AdjectiveI = 16,

    /// <summary>
    /// Nouns that become verbs with する, such as 勉強.
    /// </summary>
    SuruNoun = 32,

    /// <summary>
    /// The text as it was found, which can be any kind of word.
    /// </summary>
    Any = Ichidan | Godan | Kuru | Suru | AdjectiveI | SuruNoun
}
