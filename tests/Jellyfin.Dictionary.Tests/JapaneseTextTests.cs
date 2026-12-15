using Jellyfin.Dictionary.Japanese;
using Xunit;

namespace Jellyfin.Dictionary.Tests;

public class JapaneseTextTests
{
    [Theory]
    [InlineData('あ', true)]
    [InlineData('ア', true)]
    [InlineData('ー', true)]
    [InlineData('々', true)]
    [InlineData('食', true)]
    [InlineData('ｱ', true)]
    [InlineData('a', false)]
    [InlineData(' ', false)]
    [InlineData('、', false)]
    [InlineData('・', true)]
    [InlineData('！', false)]
    public void IsJapanese_ReturnsExpected(char c, bool expected)
    {
        Assert.Equal(expected, JapaneseText.IsJapanese(c));
    }

    [Theory]
    [InlineData("テレビ", "てれび")]
    [InlineData("コーヒー", "こーひー")]
    [InlineData("ヴァイオリン", "ゔぁいおりん")]
    [InlineData("食べる", "食べる")]
    [InlineData("ヽ", "ゝ")]
    public void ToHiragana_ReturnsExpected(string text, string expected)
    {
        Assert.Equal(expected, JapaneseText.ToHiragana(text));
    }

    [Theory]
    [InlineData("今日はテレビ。", 0, 20, 6)]
    [InlineData("今日は。テレビ", 0, 20, 3)]
    [InlineData("今日は。テレビ", 3, 20, 0)]
    [InlineData("今日は。テレビ", 4, 20, 3)]
    [InlineData("今日は。テレビ", 0, 2, 2)]
    [InlineData("今日は、テレビ", 0, 20, 7)] // 、 joins
    [InlineData("今日は、テレビ", 3, 20, 0)] // A run never starts with 、
    [InlineData("今日は、テレビ", 4, 20, 3)]
    [InlineData("今日は、テレビ", 0, 4, 3)] // Nor ends with it
    [InlineData("今日は、", 0, 20, 3)]
    [InlineData("今日は、、テレビ", 0, 20, 3)]
    [InlineData("今日は、 テレビ", 0, 20, 3)]
    public void GetJapaneseRunLength_ReturnsExpected(string text, int start, int max, int expected)
    {
        Assert.Equal(expected, JapaneseText.GetJapaneseRunLength(text, start, max));
    }
}
