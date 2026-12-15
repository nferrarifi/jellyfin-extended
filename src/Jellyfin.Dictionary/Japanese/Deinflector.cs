using System;
using System.Collections.Generic;
using MediaBrowser.Model.Dictionary;

namespace Jellyfin.Dictionary.Japanese;

/// <summary>
/// Undoes the conjugations of Japanese verbs and adjectives, to find the dictionary forms a word can come from.
/// </summary>
/// <remarks>
/// Each rule replaces an ending, such as ました with る for ichidan verbs. Conjugated forms that conjugate again,
/// such as 食べない like an adjective or 食べられる like an ichidan verb, are undone one step at a time, so
/// 食べられなかった becomes 食べられない, then 食べられる, then 食べる.
/// </remarks>
internal static class Deinflector
{
    /// <summary>
    /// The most forms to try for one word, which stops rules from going on and on.
    /// </summary>
    private const int MaxResults = 64;

    private static readonly Rule[] _rules = CreateRules();

    /// <summary>
    /// Gets the forms a word could come from: the word itself first, then each form its conjugations can be undone to.
    /// </summary>
    /// <param name="word">The word as it is in the text.</param>
    /// <returns>The forms, each with the kinds of word it has to be.</returns>
    public static IReadOnlyList<Deinflection> Deinflect(string word)
    {
        ArgumentException.ThrowIfNullOrEmpty(word);

        var results = new List<Deinflection> { new(word, WordTypes.Any, []) };
        var seen = new HashSet<(string, WordTypes)> { (word, WordTypes.Any) };

        // Each new form is tried in turn, so the forms with fewer steps come first
        for (var i = 0; i < results.Count && results.Count < MaxResults; i++)
        {
            var current = results[i];
            foreach (var rule in _rules)
            {
                if ((current.Types & rule.From) == 0
                    || (rule.TextOnly && i > 0)
                    || !current.Word.EndsWith(rule.Ending, StringComparison.Ordinal))
                {
                    continue;
                }

                var stem = current.Word[..^rule.Ending.Length];
                var form = stem + rule.Replacement;
                if (form.Length == 0 || !seen.Add((form, rule.To)))
                {
                    continue;
                }

                InflectionReason[] reasons = rule.Reason is { } reason ? [reason, .. current.Reasons] : [.. current.Reasons];
                results.Add(new Deinflection(form, rule.To, reasons));
            }
        }

        return results;
    }

    private static Rule[] CreateRules()
    {
        var rules = new List<Rule>();

        void Add(string ending, string replacement, WordTypes from, WordTypes to, InflectionReason? reason)
            => rules.Add(new Rule(ending, replacement, from, to, reason, TextOnly: false));

        // A verb stem is only looked for in the text itself, as a stem does not conjugate further
        void AddStem(string ending, string replacement, WordTypes to)
            => rules.Add(new Rule(ending, replacement, WordTypes.Any, to, InflectionReason.Stem, TextOnly: true));

        // The endings of the polite forms, which are added to the stem of a verb
        (string Ending, InflectionReason Reason)[] polite =
        [
            ("ます", InflectionReason.Polite),
            ("ました", InflectionReason.PolitePast),
            ("ません", InflectionReason.PoliteNegative),
            ("ませんでした", InflectionReason.PolitePastNegative),
            ("ましょう", InflectionReason.PoliteVolitional),
            ("なさい", InflectionReason.PoliteImperative)
        ];

        // Godan verbs: their last kana changes with the form, along the rows of the kana table
        (string U, string A, string I, string E, string O, string Te, string Ta)[] godanRows =
        [
            ("く", "か", "き", "け", "こ", "いて", "いた"),
            ("ぐ", "が", "ぎ", "げ", "ご", "いで", "いだ"),
            ("す", "さ", "し", "せ", "そ", "して", "した"),
            ("つ", "た", "ち", "て", "と", "って", "った"),
            ("ぬ", "な", "に", "ね", "の", "んで", "んだ"),
            ("ぶ", "ば", "び", "べ", "ぼ", "んで", "んだ"),
            ("む", "ま", "み", "め", "も", "んで", "んだ"),
            ("る", "ら", "り", "れ", "ろ", "って", "った"),
            ("う", "わ", "い", "え", "お", "って", "った")
        ];

        foreach (var row in godanRows)
        {
            AddGodan(row.U, row.A, row.I, row.E, row.O, row.Te, row.Ta);
        }

        // 行く is the one godan verb in く with って and った
        foreach (var iku in (string[])["行く", "いく", "逝く", "往く"])
        {
            var stem = iku[..^1];
            AddTeAndTa(stem + "って", stem + "った", iku, WordTypes.Godan);
        }

        // Godan verbs of the -aru class, such as ござる, have い in their polite forms
        AddPolite("い", "る", WordTypes.Godan);

        // Ichidan verbs: る is dropped
        Add("ない", "る", WordTypes.AdjectiveI, WordTypes.Ichidan, InflectionReason.Negative);
        Add("ず", "る", WordTypes.Any, WordTypes.Ichidan, InflectionReason.NegativeZu);
        AddStem(string.Empty, "る", WordTypes.Ichidan);
        AddPolite(string.Empty, "る", WordTypes.Ichidan);
        AddTeAndTa("て", "た", "る", WordTypes.Ichidan);
        Add("れば", "る", WordTypes.Any, WordTypes.Ichidan, InflectionReason.Conditional);
        Add("られる", "る", WordTypes.Ichidan, WordTypes.Ichidan, InflectionReason.PassiveOrPotential);
        Add("れる", "る", WordTypes.Ichidan, WordTypes.Ichidan, InflectionReason.Potential);
        Add("させる", "る", WordTypes.Ichidan, WordTypes.Ichidan, InflectionReason.Causative);
        Add("させられる", "る", WordTypes.Ichidan, WordTypes.Ichidan, InflectionReason.CausativePassive);
        Add("よう", "る", WordTypes.Any, WordTypes.Ichidan, InflectionReason.Volitional);
        Add("ろ", "る", WordTypes.Any, WordTypes.Ichidan, InflectionReason.Imperative);
        Add("よ", "る", WordTypes.Any, WordTypes.Ichidan, InflectionReason.Imperative);
        Add("たい", "る", WordTypes.AdjectiveI, WordTypes.Ichidan, InflectionReason.Want);

        // 来る, written with its kanji or in kana. Its first kana changes with the form.
        foreach (var (ko, ki, ku) in (ValueTuple<string, string, string>[])[("来", "来", "来"), ("こ", "き", "く")])
        {
            var kuru = ku + "る";
            Add(ko + "ない", kuru, WordTypes.AdjectiveI, WordTypes.Kuru, InflectionReason.Negative);
            Add(ko + "ず", kuru, WordTypes.Any, WordTypes.Kuru, InflectionReason.NegativeZu);
            AddPolite(ki, kuru, WordTypes.Kuru);
            AddTeAndTa(ki + "て", ki + "た", kuru, WordTypes.Kuru);
            Add(ku + "れば", kuru, WordTypes.Any, WordTypes.Kuru, InflectionReason.Conditional);
            Add(ko + "られる", kuru, WordTypes.Ichidan, WordTypes.Kuru, InflectionReason.PassiveOrPotential);
            Add(ko + "れる", kuru, WordTypes.Ichidan, WordTypes.Kuru, InflectionReason.Potential);
            Add(ko + "させる", kuru, WordTypes.Ichidan, WordTypes.Kuru, InflectionReason.Causative);
            Add(ko + "よう", kuru, WordTypes.Any, WordTypes.Kuru, InflectionReason.Volitional);
            Add(ko + "い", kuru, WordTypes.Any, WordTypes.Kuru, InflectionReason.Imperative);
            Add(ki + "たい", kuru, WordTypes.AdjectiveI, WordTypes.Kuru, InflectionReason.Want);
        }

        // する, alone or after a noun
        Add("しない", "する", WordTypes.AdjectiveI, WordTypes.Suru, InflectionReason.Negative);
        Add("せず", "する", WordTypes.Any, WordTypes.Suru, InflectionReason.NegativeZu);
        AddPolite("し", "する", WordTypes.Suru);
        AddTeAndTa("して", "した", "する", WordTypes.Suru);
        Add("すれば", "する", WordTypes.Any, WordTypes.Suru, InflectionReason.Conditional);
        Add("される", "する", WordTypes.Ichidan, WordTypes.Suru, InflectionReason.Passive);
        Add("させる", "する", WordTypes.Ichidan, WordTypes.Suru, InflectionReason.Causative);
        Add("させられる", "する", WordTypes.Ichidan, WordTypes.Suru, InflectionReason.CausativePassive);
        Add("しよう", "する", WordTypes.Any, WordTypes.Suru, InflectionReason.Volitional);
        Add("しろ", "する", WordTypes.Any, WordTypes.Suru, InflectionReason.Imperative);
        Add("せよ", "する", WordTypes.Any, WordTypes.Suru, InflectionReason.Imperative);
        Add("したい", "する", WordTypes.AdjectiveI, WordTypes.Suru, InflectionReason.Want);

        // A noun with する, such as 勉強する, is in the dictionary as the noun
        Add("する", string.Empty, WordTypes.Suru, WordTypes.SuruNoun, null);

        // I-adjectives, and the forms that conjugate like them, such as 食べない: い is dropped
        Add("くない", "い", WordTypes.AdjectiveI, WordTypes.AdjectiveI, InflectionReason.Negative);
        Add("かった", "い", WordTypes.Any, WordTypes.AdjectiveI, InflectionReason.Past);
        Add("くて", "い", WordTypes.Any, WordTypes.AdjectiveI, InflectionReason.TeForm);

        // The negative te-form of verbs, such as 言わないで: "without saying" or "don't say"
        Add("ないで", "ない", WordTypes.Any, WordTypes.AdjectiveI, InflectionReason.TeForm);
        Add("ければ", "い", WordTypes.Any, WordTypes.AdjectiveI, InflectionReason.Conditional);
        Add("かったら", "い", WordTypes.Any, WordTypes.AdjectiveI, InflectionReason.ConditionalTara);
        Add("かったり", "い", WordTypes.Any, WordTypes.AdjectiveI, InflectionReason.Tari);
        Add("く", "い", WordTypes.Any, WordTypes.AdjectiveI, InflectionReason.Adverbial);
        Add("さ", "い", WordTypes.Any, WordTypes.AdjectiveI, InflectionReason.Noun);
        Add("すぎる", "い", WordTypes.Ichidan, WordTypes.AdjectiveI, InflectionReason.Excessive);
        Add("そう", "い", WordTypes.Any, WordTypes.AdjectiveI, InflectionReason.Seeming);

        return [.. rules];

        void AddPolite(string stem, string dictionaryEnding, WordTypes to)
        {
            foreach (var (ending, reason) in polite)
            {
                Add(stem + ending, dictionaryEnding, WordTypes.Any, to, reason);
            }
        }

        // The te-form and the past, and the forms made from them
        void AddTeAndTa(string te, string ta, string dictionaryEnding, WordTypes to)
        {
            Add(te, dictionaryEnding, WordTypes.Any, to, InflectionReason.TeForm);
            Add(ta, dictionaryEnding, WordTypes.Any, to, InflectionReason.Past);
            Add(ta + "ら", dictionaryEnding, WordTypes.Any, to, InflectionReason.ConditionalTara);
            Add(ta + "り", dictionaryEnding, WordTypes.Any, to, InflectionReason.Tari);

            // ている is a verb of its own, and conjugates like an ichidan verb. It is often shortened to てる.
            Add(te + "いる", dictionaryEnding, WordTypes.Ichidan, to, InflectionReason.Progressive);
            Add(te + "る", dictionaryEnding, WordTypes.Ichidan, to, InflectionReason.Progressive);
        }

        void AddGodan(string u, string a, string i, string e, string o, string te, string ta)
        {
            var w = WordTypes.Godan;
            Add(a + "ない", u, WordTypes.AdjectiveI, w, InflectionReason.Negative);
            Add(a + "ず", u, WordTypes.Any, w, InflectionReason.NegativeZu);
            AddPolite(i, u, w);
            AddStem(i, u, w);
            Add(i + "たい", u, WordTypes.AdjectiveI, w, InflectionReason.Want);
            AddTeAndTa(te, ta, u, w);
            Add(e + "ば", u, WordTypes.Any, w, InflectionReason.Conditional);
            Add(e + "る", u, WordTypes.Ichidan, w, InflectionReason.Potential);
            Add(e, u, WordTypes.Any, w, InflectionReason.Imperative);
            Add(o + "う", u, WordTypes.Any, w, InflectionReason.Volitional);
            Add(a + "れる", u, WordTypes.Ichidan, w, InflectionReason.Passive);
            Add(a + "せる", u, WordTypes.Ichidan, w, InflectionReason.Causative);
            Add(a + "せられる", u, WordTypes.Ichidan, w, InflectionReason.CausativePassive);
            Add(a + "される", u, WordTypes.Ichidan, w, InflectionReason.CausativePassive);
        }
    }

    /// <summary>
    /// Replaces an ending with another.
    /// </summary>
    /// <param name="Ending">The ending of the conjugated form.</param>
    /// <param name="Replacement">What it is replaced with.</param>
    /// <param name="From">The kinds of word the conjugated form can be, for the rule to apply.</param>
    /// <param name="To">The kinds of word the result is.</param>
    /// <param name="Reason">The conjugation this undoes, or <c>null</c> when it only changes how the word is found.</param>
    /// <param name="TextOnly">Whether the rule only applies to the text as it was found.</param>
    private sealed record Rule(string Ending, string Replacement, WordTypes From, WordTypes To, InflectionReason? Reason, bool TextOnly);
}
