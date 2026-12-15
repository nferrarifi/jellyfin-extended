using MediaBrowser.Model.Dictionary;

namespace MediaBrowser.Controller.Dictionary;

/// <summary>
/// A Japanese to English dictionary that finds the words in a text, conjugated or not.
/// </summary>
public interface IJapaneseDictionary
{
    /// <summary>
    /// Gets whether the dictionary can be used.
    /// </summary>
    DictionaryStatus Status { get; }

    /// <summary>
    /// Gets what the dictionary is and whether it can be used.
    /// </summary>
    /// <returns>The information.</returns>
    DictionaryInfoDto GetInfo();

    /// <summary>
    /// Finds the words that start at each place in a text, such as a line of subtitles.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The words, at each place where one starts.</returns>
    DictionaryLookupResultDto Lookup(string text);
}
