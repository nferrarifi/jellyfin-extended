using System.IO;
using System.Linq;
using System.Threading;
using Jellyfin.Dictionary.Japanese;
using Xunit;

namespace Jellyfin.Dictionary.Tests;

public class JmdictParserTests
{
    internal static string SamplePath => Path.Combine(System.AppContext.BaseDirectory, "Test Data", "JMdict_sample.xml");

    [Fact]
    public void Parse_ReadsEntries()
    {
        var parser = new JmdictParser();
        using var stream = File.OpenRead(SamplePath);

        var entries = parser.Parse(stream, CancellationToken.None).ToList();

        Assert.Equal(19, entries.Count);
        Assert.Equal("2026-01-02", parser.DataDate);

        var taberu = entries.Single(e => e.Id == 1358280);
        Assert.True(taberu.IsCommon);
        Assert.Equal(["食べる", "喰べる"], taberu.Kanji.Select(k => k.Text));
        Assert.Equal(["sK"], taberu.Kanji[1].Info);
        Assert.Equal("たべる", Assert.Single(taberu.Readings).Text);
        Assert.Equal(["to eat"], taberu.Senses[0].Glosses);
        Assert.Equal(["v1", "vt"], taberu.Senses[0].PartsOfSpeech);
    }

    [Fact]
    public void Parse_SenseWithoutPartsOfSpeech_HasThoseOfTheOneBefore()
    {
        using var stream = File.OpenRead(SamplePath);

        var taberu = new JmdictParser().Parse(stream, CancellationToken.None).Single(e => e.Id == 1358280);

        Assert.Equal(["v1", "vt"], taberu.Senses[1].PartsOfSpeech);
        Assert.Equal(["to live on (e.g. a salary)", "to live off"], taberu.Senses[1].Glosses);
    }

    [Fact]
    public void Parse_ReadsCodesRestrictionsAndNotes()
    {
        using var stream = File.OpenRead(SamplePath);
        var entries = new JmdictParser().Parse(stream, CancellationToken.None).ToDictionary(e => e.Id);

        var ii = entries[1605820].Readings[1];
        Assert.Equal("いい", ii.Text);
        Assert.Equal(["良い"], ii.AppliesToKanji);
        Assert.Equal(["uk"], entries[1605820].Senses[0].Misc);

        Assert.Equal(["food"], entries[1358300].Senses[0].Fields);
        Assert.Equal(["ksb"], entries[1001510].Senses[0].Dialects);
        Assert.Equal("pronounced わ", entries[2028920].Senses[0].Info);
        Assert.Equal(["きょう"], entries[1188270].Senses[0].AppliesToReadings);
        Assert.True(entries[1082520].IsCommon);
        Assert.False(entries[1001510].IsCommon);

        var sozatsu = entries[9000001];
        Assert.Equal("粗&雑", sozatsu.Kanji[0].Text);
        Assert.True(sozatsu.Readings[0].IsNotKanjiReading);
        Assert.Equal(["rough & ready"], sozatsu.Senses[0].Glosses);
    }
}
