using System;

namespace Jellyfin.Dictionary.Japanese;

/// <summary>
/// Helpers for Japanese text.
/// </summary>
internal static class JapaneseText
{
    /// <summary>
    /// Gets a value indicating whether a character can be part of a Japanese word: kana, kanji, or marks such as
    /// the long vowel mark ー and the repetition mark 々.
    /// </summary>
    /// <param name="c">The character.</param>
    /// <returns><c>true</c> when it can.</returns>
    public static bool IsJapanese(char c)
        => c is (>= '぀' and <= 'ヿ') // Hiragana and katakana, with ー
            or (>= '々' and <= '〇') // 々 〆 〇
            or (>= '㐀' and <= '䶿') // Kanji, extension A
            or (>= '一' and <= '鿿') // Kanji
            or (>= '豈' and <= '﫿') // Compatibility kanji
            or (>= 'ｦ' and <= 'ﾟ'); // Half-width katakana

    /// <summary>
    /// Gets a value indicating whether a character can join two parts of one dictionary entry, as the comma in
    /// 井の中の蛙、大海を知らず does. It is never the first or last character of a word.
    /// </summary>
    /// <param name="c">The character.</param>
    /// <returns><c>true</c> when it can.</returns>
    public static bool IsJoiner(char c) => c == '、';

    /// <summary>
    /// Gets the number of characters from a place in a text that can be part of a Japanese word. The run starts
    /// and ends with a Japanese character; a joiner such as 、 is counted only between two of them.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The place to start at.</param>
    /// <param name="max">The most characters to count.</param>
    /// <returns>The number of characters.</returns>
    public static int GetJapaneseRunLength(string text, int start, int max)
    {
        ArgumentNullException.ThrowIfNull(text);

        var length = 0;
        while (length < max && start + length < text.Length)
        {
            var c = text[start + length];
            if (IsJapanese(c))
            {
                length++;
            }
            else if (IsJoiner(c)
                && length > 0
                && length + 1 < max
                && start + length + 1 < text.Length
                && IsJapanese(text[start + length + 1]))
            {
                length += 2;
            }
            else
            {
                break;
            }
        }

        return length;
    }

    /// <summary>
    /// Writes katakana as hiragana, so a word is found however its kana are written. Other characters are kept.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The text with hiragana.</returns>
    public static string ToHiragana(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        if (!text.AsSpan().ContainsAnyInRange('ァ', 'ヾ'))
        {
            return text;
        }

        return string.Create(text.Length, text, static (span, source) =>
        {
            for (var i = 0; i < source.Length; i++)
            {
                var c = source[i];
                span[i] = c switch
                {
                    >= 'ァ' and <= 'ヶ' => (char)(c - 0x60), // ァ-ヶ to ぁ-ゖ
                    'ヽ' or 'ヾ' => (char)(c - 0x60), // ヽヾ to ゝゞ
                    _ => c
                };
            }
        });
    }
}
