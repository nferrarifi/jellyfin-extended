using System;
using System.IO;
using System.Linq;
using System.Threading;
using Jellyfin.Dictionary.Japanese;
using MediaBrowser.Model.Dictionary;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using R = MediaBrowser.Model.Dictionary.InflectionReason;

namespace Jellyfin.Dictionary.Tests;

public sealed class JapaneseDictionaryTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("jellyfin-dictionary-").FullName;

    private string DatabasePath => Path.Combine(_directory, "data", "jmdict.db");

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Directory.Delete(_directory, true);
    }

    [Fact]
    public void Status_WithoutSource_IsUnavailable()
    {
        var dictionary = Create(Path.Combine(_directory, "missing.xml"));
        Assert.Equal(DictionaryStatus.Unavailable, dictionary.Status);

        dictionary.Load(CancellationToken.None);

        Assert.Equal(DictionaryStatus.Unavailable, dictionary.Status);
        Assert.Equal(DictionaryStatus.Unavailable, dictionary.Lookup("食べる").Status);
    }

    [Fact]
    public void Lookup_BeforeLoad_IsLoadingAndFindsNothing()
    {
        var result = Create(JmdictParserTests.SamplePath).Lookup("食べる");

        Assert.Equal(DictionaryStatus.Loading, result.Status);
        Assert.Empty(result.Matches);
    }

    [Fact]
    public void Load_BuildsDatabase()
    {
        var dictionary = Load();

        Assert.Equal(DictionaryStatus.Ready, dictionary.Status);
        var info = dictionary.GetInfo();
        Assert.Equal(19, info.EntryCount);
        Assert.Equal("2026-01-02", info.DataDate);
        Assert.Contains("EDRDG", info.Attribution, StringComparison.Ordinal);
        Assert.True(File.Exists(DatabasePath));
        Assert.False(File.Exists(DatabasePath + ".tmp"));
    }

    [Fact]
    public void Load_SameSource_ReusesDatabase()
    {
        Load();
        var builtAt = File.GetLastWriteTimeUtc(DatabasePath);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        var dictionary = Load();

        Assert.Equal(DictionaryStatus.Ready, dictionary.Status);
        Assert.Equal(builtAt, File.GetLastWriteTimeUtc(DatabasePath));
    }

    [Fact]
    public void Load_ChangedSource_RebuildsDatabase()
    {
        var source = Path.Combine(_directory, "JMdict.xml");
        File.Copy(JmdictParserTests.SamplePath, source);
        Load(source);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        // A newer dictionary without テレビ
        var text = File.ReadAllText(source);
        var start = text.IndexOf("<entry>\n<ent_seq>1082520", StringComparison.Ordinal);
        var end = text.IndexOf("</entry>", start, StringComparison.Ordinal) + "</entry>".Length;
        File.WriteAllText(source, text.Remove(start, end - start));

        var dictionary = Load(source);

        Assert.Equal(18, dictionary.GetInfo().EntryCount);
        Assert.Empty(dictionary.Lookup("テレビ").Matches);
    }

    [Fact]
    public void Load_DamagedSource_Fails()
    {
        var source = Path.Combine(_directory, "JMdict.xml");
        File.WriteAllText(source, "<JMdict><entry><ent_seq>1</ent_seq>");

        var dictionary = Load(source);

        Assert.Equal(DictionaryStatus.Failed, dictionary.Status);
        Assert.Equal(DictionaryStatus.Failed, dictionary.Lookup("食べる").Status);
    }

    [Fact]
    public void Lookup_FindsWordsAtEachPlace()
    {
        var result = Load().Lookup("今日は食べ物を食べました。");

        Assert.Equal(DictionaryStatus.Ready, result.Status);
        // し at 10 starts した, the past of する
        Assert.Equal([0, 2, 3, 7, 10], result.Matches.Select(m => m.Offset));

        var kyou = result.Matches[0];
        Assert.Equal(2, kyou.Length);
        Assert.Equal(1188270, kyou.Words[0].EntryId);

        // The longest word comes first: 食べ物, not 食べる
        var tabemono = result.Matches[2];
        Assert.Equal(3, tabemono.Length);
        Assert.Equal([1358300, 1358280], tabemono.Words.Select(w => w.EntryId));

        var tabemashita = result.Matches[3];
        Assert.Equal(5, tabemashita.Length);
        var word = Assert.Single(tabemashita.Words);
        Assert.Equal("食べる", word.DictionaryForm);
        Assert.Equal([R.PolitePast], word.Inflections);

        // Each entry is sent once, with its meanings
        Assert.Equal([1157170, 1188270, 1358280, 1358300, 2028920], result.Entries.Select(e => e.Id));
        Assert.Equal("to eat", result.Entries.Single(e => e.Id == 1358280).Senses[0].Glosses[0]);
    }

    [Theory]
    [InlineData("テレビ", 1082520, "テレビ")] // Katakana
    [InlineData("たべた", 1358280, "たべる")] // Kana only
    [InlineData("喰べた", 1358280, "喰べる")] // A search-only form
    [InlineData("勉強しなかった", 1307990, "勉強")] // A noun with する
    [InlineData("高くなかった", 1280140, "高い")]
    [InlineData("いかなかった", 1578850, "いく")]
    [InlineData("きました", 1547720, "くる")]
    [InlineData("よかった", 1605820, "よい")]
    [InlineData("井の中の蛙、大海を知らず", 9000002, "井の中の蛙、大海を知らず")] // A saying with 、
    [InlineData("井の中の蛙大海を知らず", 9000002, "井の中の蛙大海を知らず")]
    [InlineData("いのなかのかわず、たいかいをしらず", 9000002, "いのなかのかわず、たいかいをしらず")]
    [InlineData("猿も木から落ちた", 9000003, "猿も木から落ちる")] // A conjugated saying
    [InlineData("きゅうちょうふところにいればりょうしもころさず", 9000004, "きゅうちょうふところにいればりょうしもころさず")] // 23 characters
    public void Lookup_FindsWord(string text, long entryId, string dictionaryForm)
    {
        var match = Load().Lookup(text).Matches[0];

        Assert.Equal(text.Length, match.Length);
        var word = match.Words[0];
        Assert.Equal(entryId, word.EntryId);
        Assert.Equal(dictionaryForm, word.DictionaryForm);
    }

    [Fact]
    public void Lookup_ConjugatedSaying_KeepsItsConjugation()
    {
        var word = Load().Lookup("猿も木から落ちた").Matches[0].Words[0];

        Assert.Equal([R.Past], word.Inflections);
    }

    [Fact]
    public void Lookup_Comma_JoinsOnlyWordsThatHaveOne()
    {
        // 、 between two words: each is found on its own, and nothing starts or ends at the comma
        var result = Load().Lookup("今日は、テレビ");

        Assert.Equal([0, 2, 4], result.Matches.Select(m => m.Offset));
        Assert.Equal([2, 1, 3], result.Matches.Select(m => m.Length));
    }

    [Fact]
    public void Lookup_SayingInsideALine_IsFoundWithTheWordsAroundIt()
    {
        var result = Load().Lookup("今日は井の中の蛙、大海を知らずだ");

        var saying = result.Matches.Single(m => m.Offset == 3);
        Assert.Equal(12, saying.Length);
        Assert.Equal(9000002, saying.Words[0].EntryId);
        Assert.Contains(result.Matches, m => m.Offset == 0 && m.Words[0].EntryId == 1188270);
    }

    [Fact]
    public void Lookup_LongRun_FindsWordsPastTheLongestWord()
    {
        // 40 characters without a break: the words at the end are still found
        var text = new string('ぬ', 37) + "テレビ";

        var match = Load().Lookup(text).Matches.Single();

        Assert.Equal(37, match.Offset);
        Assert.Equal(1082520, match.Words[0].EntryId);
    }

    [Fact]
    public void Lookup_ConjugatedForm_OnlyMatchesWordsThatConjugateThatWay()
    {
        // 勉強 is a noun with する, so 勉強る is not undone to it, and 書く is not an ichidan verb
        var dictionary = Load();

        Assert.DoesNotContain(dictionary.Lookup("書た").Matches.SelectMany(m => m.Words), w => w.EntryId == 1352330);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Hello, world!")]
    [InlineData("。、！")]
    [InlineData("、、、")]
    public void Lookup_NoJapanese_FindsNothing(string text)
    {
        var result = Load().Lookup(text);

        Assert.Equal(DictionaryStatus.Ready, result.Status);
        Assert.Empty(result.Matches);
        Assert.Empty(result.Entries);
    }

    private JapaneseDictionary Create(string source) => new(source, DatabasePath, NullLogger<JapaneseDictionary>.Instance);

    private JapaneseDictionary Load(string? source = null)
    {
        var dictionary = Create(source ?? JmdictParserTests.SamplePath);
        dictionary.Load(CancellationToken.None);
        return dictionary;
    }
}
