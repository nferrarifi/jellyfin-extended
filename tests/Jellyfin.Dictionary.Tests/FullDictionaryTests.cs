using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Jellyfin.Dictionary.Japanese;
using MediaBrowser.Model.Dictionary;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using R = MediaBrowser.Model.Dictionary.InflectionReason;

namespace Jellyfin.Dictionary.Tests;

/// <summary>
/// Tests with the whole JMdict that ships with the server. Preparing it takes a while, so these only run when asked
/// for, with the explicit option of the test runner.
/// </summary>
public sealed class FullDictionaryTests : IDisposable
{
    private static readonly string[] _lines =
    [
        "今日は本当にありがとうございました。",
        "食べさせられなかったのは仕方がない",
        "彼女はテレビを見ながら勉強していた",
        "もう行かなければならないんだ",
        "こんなに高くなかったら買えたのに",
        "お前はもう死んでいる",
        "そんなこと、言わないでくださいよ！",
        "まさに井の中の蛙、大海を知らずだな",
        "きゅうちょうふところにいればりょうしもころさずというからね",
        "あいつは猿も木から落ちたってところだ"
    ];

    private readonly string _directory = Directory.CreateTempSubdirectory("jellyfin-dictionary-").FullName;

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Directory.Delete(_directory, true);
    }

    [Fact(Explicit = true)]
    public void FullDictionary_FindsWordsQuickly()
    {
        var output = TestContext.Current.TestOutputHelper!;
        var databasePath = Path.Combine(_directory, "jmdict.db");
        var dictionary = new JapaneseDictionary(
            Path.Combine(AppContext.BaseDirectory, "Dictionary", "JMdict_e.gz"),
            databasePath,
            NullLogger<JapaneseDictionary>.Instance);

        var build = Stopwatch.StartNew();
        dictionary.Load(CancellationToken.None);
        build.Stop();
        Assert.Equal(DictionaryStatus.Ready, dictionary.Status);
        var info = dictionary.GetInfo();
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Built {info.EntryCount} entries from {info.DataDate} in {build.Elapsed.TotalSeconds:F1} s, {new FileInfo(databasePath).Length / 1024.0 / 1024.0:F1} MB"));
        Assert.True(info.EntryCount > 200_000);

        // The first lookup opens the database
        dictionary.Lookup(_lines[0]);

        foreach (var line in _lines)
        {
            var lookup = Stopwatch.StartNew();
            var result = dictionary.Lookup(line);
            lookup.Stop();
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{lookup.Elapsed.TotalMilliseconds,6:F1} ms  {line.Length,2} chars  {result.Matches.Count,2} places  {result.Entries.Count,3} entries  {line}"));
            Assert.InRange(lookup.Elapsed.TotalMilliseconds, 0, 100);
        }

        AssertWord(dictionary, "食べさせられなかったのは", 0, "食べる", [R.CausativePassive, R.Negative, R.Past]);
        AssertWord(dictionary, "勉強していた", 0, "勉強", [R.Progressive, R.Past]);
        AssertWord(dictionary, "行かなければ", 0, "行く", [R.Negative, R.Conditional]);
        AssertWord(dictionary, "高くなかったら", 0, "高い", [R.Negative, R.ConditionalTara]);
        AssertWord(dictionary, "死んでいる", 0, "死ぬ", [R.Progressive]);
        AssertWord(dictionary, "言わないで", 0, "言う", [R.Negative, R.TeForm]);

        // Sayings: with 、, long kana, conjugated
        AssertWord(dictionary, "まさに井の中の蛙、大海を知らずだな", 3, "井の中の蛙、大海を知らず", []);
        AssertWord(dictionary, "勝ちに不思議の勝ちあり、負けに不思議の負けなし", 0, "勝ちに不思議の勝ちあり、負けに不思議の負けなし", []);
        AssertWord(dictionary, "きゅうちょうふところにいればりょうしもころさず", 0, "きゅうちょうふところにいればりょうしもころさず", []);
        AssertWord(dictionary, "あいつは猿も木から落ちたってところだ", 4, "猿も木から落ちる", [R.Past]);
    }

    private static void AssertWord(JapaneseDictionary dictionary, string text, int offset, string dictionaryForm, R[] reasons)
    {
        var match = dictionary.Lookup(text).Matches.Single(m => m.Offset == offset);
        Assert.Contains(match.Words, w => w.DictionaryForm == dictionaryForm && w.Inflections.SequenceEqual(reasons));
    }
}
