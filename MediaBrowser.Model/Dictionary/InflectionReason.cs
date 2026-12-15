namespace MediaBrowser.Model.Dictionary;

/// <summary>
/// A way a Japanese word was conjugated, from its dictionary form to the form found in the text.
/// </summary>
public enum InflectionReason
{
    /// <summary>Negative, such as 食べない.</summary>
    Negative,

    /// <summary>Negative with -zu, such as 食べず.</summary>
    NegativeZu,

    /// <summary>Past, such as 食べた.</summary>
    Past,

    /// <summary>Polite, such as 食べます.</summary>
    Polite,

    /// <summary>Polite past, such as 食べました.</summary>
    PolitePast,

    /// <summary>Polite negative, such as 食べません.</summary>
    PoliteNegative,

    /// <summary>Polite past negative, such as 食べませんでした.</summary>
    PolitePastNegative,

    /// <summary>Polite volitional, such as 食べましょう.</summary>
    PoliteVolitional,

    /// <summary>Polite imperative, such as 食べなさい.</summary>
    PoliteImperative,

    /// <summary>The te-form, such as 食べて.</summary>
    TeForm,

    /// <summary>Conditional with -ba, such as 食べれば.</summary>
    Conditional,

    /// <summary>Conditional with -tara, such as 食べたら.</summary>
    ConditionalTara,

    /// <summary>Listing actions with -tari, such as 食べたり.</summary>
    Tari,

    /// <summary>Potential, such as 読める.</summary>
    Potential,

    /// <summary>Passive, such as 読まれる.</summary>
    Passive,

    /// <summary>Passive or potential, which are the same for some verbs, such as 食べられる.</summary>
    PassiveOrPotential,

    /// <summary>Causative, such as 食べさせる.</summary>
    Causative,

    /// <summary>Causative passive, such as 食べさせられる.</summary>
    CausativePassive,

    /// <summary>Volitional, such as 食べよう.</summary>
    Volitional,

    /// <summary>Imperative, such as 食べろ.</summary>
    Imperative,

    /// <summary>Wanting to, such as 食べたい.</summary>
    Want,

    /// <summary>Progressive or resulting state, such as 食べている.</summary>
    Progressive,

    /// <summary>An adjective used as an adverb, such as 早く.</summary>
    Adverbial,

    /// <summary>An adjective made a noun, such as 高さ.</summary>
    Noun,

    /// <summary>Too much, such as 高すぎる.</summary>
    Excessive,

    /// <summary>Seeming, such as 高そう.</summary>
    Seeming,

    /// <summary>The stem of a verb, as in compound verbs such as 食べ始める or 読み終わる.</summary>
    Stem
}
