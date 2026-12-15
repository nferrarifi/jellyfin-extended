using System.Linq;
using Jellyfin.Dictionary.Japanese;
using MediaBrowser.Model.Dictionary;
using Xunit;
using R = MediaBrowser.Model.Dictionary.InflectionReason;

namespace Jellyfin.Dictionary.Tests;

public class DeinflectorTests
{
    public static TheoryData<string, string, int, R[]> Cases => new()
    {
        // Ichidan
        { "食べない", "食べる", (int)WordTypes.Ichidan, [R.Negative] },
        { "食べました", "食べる", (int)WordTypes.Ichidan, [R.PolitePast] },
        { "食べませんでした", "食べる", (int)WordTypes.Ichidan, [R.PolitePastNegative] },
        { "食べて", "食べる", (int)WordTypes.Ichidan, [R.TeForm] },
        { "食べたら", "食べる", (int)WordTypes.Ichidan, [R.ConditionalTara] },
        { "食べれば", "食べる", (int)WordTypes.Ichidan, [R.Conditional] },
        { "食べよう", "食べる", (int)WordTypes.Ichidan, [R.Volitional] },
        { "食べている", "食べる", (int)WordTypes.Ichidan, [R.Progressive] },
        { "食べてる", "食べる", (int)WordTypes.Ichidan, [R.Progressive] },
        { "食べなかった", "食べる", (int)WordTypes.Ichidan, [R.Negative, R.Past] },
        { "食べたくない", "食べる", (int)WordTypes.Ichidan, [R.Want, R.Negative] },
        { "食べさせられなかった", "食べる", (int)WordTypes.Ichidan, [R.CausativePassive, R.Negative, R.Past] },
        { "食べていました", "食べる", (int)WordTypes.Ichidan, [R.Progressive, R.PolitePast] },
        { "食べ", "食べる", (int)WordTypes.Ichidan, [R.Stem] },

        // Godan, along each row
        { "書かない", "書く", (int)WordTypes.Godan, [R.Negative] },
        { "書きます", "書く", (int)WordTypes.Godan, [R.Polite] },
        { "書いた", "書く", (int)WordTypes.Godan, [R.Past] },
        { "書ける", "書く", (int)WordTypes.Godan, [R.Potential] },
        { "書けば", "書く", (int)WordTypes.Godan, [R.Conditional] },
        { "書こう", "書く", (int)WordTypes.Godan, [R.Volitional] },
        { "書かれた", "書く", (int)WordTypes.Godan, [R.Passive, R.Past] },
        { "読んだ", "読む", (int)WordTypes.Godan, [R.Past] },
        { "読み", "読む", (int)WordTypes.Godan, [R.Stem] },
        { "読んでいる", "読む", (int)WordTypes.Godan, [R.Progressive] },
        { "待って", "待つ", (int)WordTypes.Godan, [R.TeForm] },
        { "言わないで", "言う", (int)WordTypes.Godan, [R.Negative, R.TeForm] },
        { "買わない", "買う", (int)WordTypes.Godan, [R.Negative] },
        { "泳いだ", "泳ぐ", (int)WordTypes.Godan, [R.Past] },
        { "話した", "話す", (int)WordTypes.Godan, [R.Past] },
        { "行った", "行く", (int)WordTypes.Godan, [R.Past] },
        { "ございます", "ござる", (int)WordTypes.Godan, [R.Polite] },

        // 来る and する
        { "来ない", "来る", (int)WordTypes.Kuru, [R.Negative] },
        { "来ました", "来る", (int)WordTypes.Kuru, [R.PolitePast] },
        { "こなかった", "くる", (int)WordTypes.Kuru, [R.Negative, R.Past] },
        { "きて", "くる", (int)WordTypes.Kuru, [R.TeForm] },
        { "しなかった", "する", (int)WordTypes.Suru, [R.Negative, R.Past] },
        { "させられた", "する", (int)WordTypes.Suru, [R.CausativePassive, R.Past] },
        { "勉強した", "勉強", (int)WordTypes.SuruNoun, [R.Past] },
        { "勉強します", "勉強", (int)WordTypes.SuruNoun, [R.Polite] },

        // I-adjectives
        { "高くない", "高い", (int)WordTypes.AdjectiveI, [R.Negative] },
        { "高かった", "高い", (int)WordTypes.AdjectiveI, [R.Past] },
        { "高くなかった", "高い", (int)WordTypes.AdjectiveI, [R.Negative, R.Past] },
        { "高くて", "高い", (int)WordTypes.AdjectiveI, [R.TeForm] },
        { "高ければ", "高い", (int)WordTypes.AdjectiveI, [R.Conditional] },
        { "高く", "高い", (int)WordTypes.AdjectiveI, [R.Adverbial] },
        { "高さ", "高い", (int)WordTypes.AdjectiveI, [R.Noun] },
        { "高すぎる", "高い", (int)WordTypes.AdjectiveI, [R.Excessive] },
        { "よかった", "よい", (int)WordTypes.AdjectiveI, [R.Past] }
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void Deinflect_FindsDictionaryForm(string word, string dictionaryForm, int type, R[] reasons)
    {
        var results = Deinflector.Deinflect(word);

        Assert.Contains(results, r => r.Word == dictionaryForm && r.Types.HasFlag((WordTypes)type) && r.Reasons.SequenceEqual(reasons));
    }

    [Fact]
    public void Deinflect_KeepsWordFirst()
    {
        var first = Deinflector.Deinflect("食べた")[0];

        Assert.Equal("食べた", first.Word);
        Assert.Equal(WordTypes.Any, first.Types);
        Assert.Empty(first.Reasons);
    }

    [Theory]
    [InlineData("食べた")]
    [InlineData("食べさせられなかった")]
    [InlineData("ありませんでした")]
    public void Deinflect_GivesFewForms(string word)
    {
        // Each form is looked up, so they have to stay few
        Assert.InRange(Deinflector.Deinflect(word).Count, 1, 64);
    }

    [Fact]
    public void Deinflect_UnconjugatedNoun_GivesItselfAndAPossibleStem()
    {
        // テレビ could be the stem of an ichidan verb テレビる, which the dictionary does not have
        Assert.Equal(["テレビ", "テレビる"], Deinflector.Deinflect("テレビ").Select(r => r.Word));
    }
}
