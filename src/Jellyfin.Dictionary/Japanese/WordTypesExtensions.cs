using System;
using System.Collections.Generic;

namespace Jellyfin.Dictionary.Japanese;

/// <summary>
/// Helpers for <see cref="WordTypes"/>.
/// </summary>
internal static class WordTypesExtensions
{
    /// <summary>
    /// Gets the kinds of word that JMdict parts of speech are.
    /// </summary>
    /// <param name="partsOfSpeech">The JMdict codes of the parts of speech.</param>
    /// <returns>The kinds of word, or <see cref="WordTypes.None"/> for words that do not conjugate.</returns>
    public static WordTypes FromPartsOfSpeech(IEnumerable<string> partsOfSpeech)
    {
        ArgumentNullException.ThrowIfNull(partsOfSpeech);

        var types = WordTypes.None;
        foreach (var code in partsOfSpeech)
        {
            types |= code switch
            {
                "v1" or "v1-s" or "vz" => WordTypes.Ichidan,
                "vk" => WordTypes.Kuru,
                "vs-i" or "vs-s" => WordTypes.Suru,
                "vs" => WordTypes.SuruNoun,
                "adj-i" or "adj-ix" => WordTypes.AdjectiveI,
                _ when code.StartsWith("v5", StringComparison.Ordinal) => WordTypes.Godan,
                _ => WordTypes.None
            };
        }

        return types;
    }
}
