using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;
using MediaBrowser.Model.Dictionary;

namespace Jellyfin.Dictionary.Japanese;

/// <summary>
/// Reads the entries of the JMdict dictionary file.
/// </summary>
/// <remarks>
/// JMdict writes its codes, such as parts of speech, as XML entities like <c>&amp;v1;</c>. They are read as
/// their names, not expanded to their descriptions.
/// </remarks>
internal sealed partial class JmdictParser
{
    /// <summary>
    /// The priority markers of common words, as JMdict explains them.
    /// </summary>
    private static readonly HashSet<string> _commonMarkers = ["news1", "ichi1", "spec1", "spec2", "gai1"];

    /// <summary>
    /// Gets the date the file was published, such as 2026-12-15, once it has been read up to its entries.
    /// </summary>
    public string? DataDate { get; private set; }

    /// <summary>
    /// Reads the entries of a dictionary file.
    /// </summary>
    /// <param name="stream">The file, as XML.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The entries, as they are read.</returns>
    public IEnumerable<DictionaryEntryDto> Parse(Stream stream, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);

#pragma warning disable CA3075 // The DTD is the file's own, and only its entity names are used: nothing is expanded or downloaded
        using var reader = new XmlTextReader(stream)
        {
            DtdProcessing = DtdProcessing.Parse,
            EntityHandling = EntityHandling.ExpandCharEntities,
            XmlResolver = null,
            Namespaces = false,
            WhitespaceHandling = WhitespaceHandling.None
        };
#pragma warning restore CA3075

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Comment && DataDate is null)
            {
                var match = CreatedDateRegex().Match(reader.Value);
                if (match.Success)
                {
                    DataDate = match.Groups[1].Value;
                }
            }
            else if (reader.NodeType == XmlNodeType.Element && reader.Name == "entry")
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return ReadEntry(reader);
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether an entry's priority markers make it a common word.
    /// </summary>
    /// <param name="markers">The markers.</param>
    /// <returns><c>true</c> when they do.</returns>
    private static bool IsCommon(List<string> markers) => markers.Exists(_commonMarkers.Contains);

    private static DictionaryEntryDto ReadEntry(XmlTextReader reader)
    {
        long id = 0;
        var kanji = new List<DictionaryKanjiDto>();
        var readings = new List<DictionaryReadingDto>();
        var senses = new List<DictionarySenseDto>();
        IReadOnlyList<string> lastPartsOfSpeech = [];

        while (reader.Read() && !(reader.NodeType == XmlNodeType.EndElement && reader.Name == "entry"))
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            switch (reader.Name)
            {
                case "ent_seq":
                    id = long.Parse(ReadText(reader), System.Globalization.CultureInfo.InvariantCulture);
                    break;
                case "k_ele":
                    kanji.Add(ReadKanji(reader));
                    break;
                case "r_ele":
                    readings.Add(ReadReading(reader));
                    break;
                case "sense":
                    var sense = ReadSense(reader);

                    // A sense without parts of speech has those of the one before it
                    if (sense.PartsOfSpeech.Count == 0)
                    {
                        sense.PartsOfSpeech = lastPartsOfSpeech;
                    }

                    lastPartsOfSpeech = sense.PartsOfSpeech;
                    senses.Add(sense);
                    break;
            }
        }

        return new DictionaryEntryDto
        {
            Id = id,
            IsCommon = kanji.Exists(k => k.IsCommon) || readings.Exists(r => r.IsCommon),
            Kanji = kanji,
            Readings = readings,
            Senses = senses
        };
    }

    private static DictionaryKanjiDto ReadKanji(XmlTextReader reader)
    {
        var text = string.Empty;
        var info = new List<string>();
        var priorities = new List<string>();
        foreach (var name in ReadChildren(reader, "k_ele"))
        {
            switch (name)
            {
                case "keb":
                    text = ReadText(reader);
                    break;
                case "ke_inf":
                    info.Add(ReadCode(reader));
                    break;
                case "ke_pri":
                    priorities.Add(ReadText(reader));
                    break;
            }
        }

        return new DictionaryKanjiDto { Text = text, IsCommon = IsCommon(priorities), Info = info };
    }

    private static DictionaryReadingDto ReadReading(XmlTextReader reader)
    {
        var reading = new DictionaryReadingDto();
        var appliesTo = new List<string>();
        var info = new List<string>();
        var priorities = new List<string>();
        foreach (var name in ReadChildren(reader, "r_ele"))
        {
            switch (name)
            {
                case "reb":
                    reading.Text = ReadText(reader);
                    break;
                case "re_nokanji":
                    reading.IsNotKanjiReading = true;
                    break;
                case "re_restr":
                    appliesTo.Add(ReadText(reader));
                    break;
                case "re_inf":
                    info.Add(ReadCode(reader));
                    break;
                case "re_pri":
                    priorities.Add(ReadText(reader));
                    break;
            }
        }

        reading.IsCommon = IsCommon(priorities);
        reading.AppliesToKanji = appliesTo;
        reading.Info = info;
        return reading;
    }

    private static DictionarySenseDto ReadSense(XmlTextReader reader)
    {
        var partsOfSpeech = new List<string>();
        var glosses = new List<string>();
        var misc = new List<string>();
        var fields = new List<string>();
        var dialects = new List<string>();
        var appliesToKanji = new List<string>();
        var appliesToReadings = new List<string>();
        string? info = null;
        foreach (var name in ReadChildren(reader, "sense"))
        {
            switch (name)
            {
                case "pos":
                    partsOfSpeech.Add(ReadCode(reader));
                    break;
                case "gloss":
                    glosses.Add(ReadText(reader));
                    break;
                case "misc":
                    misc.Add(ReadCode(reader));
                    break;
                case "field":
                    fields.Add(ReadCode(reader));
                    break;
                case "dial":
                    dialects.Add(ReadCode(reader));
                    break;
                case "s_inf":
                    info = ReadText(reader);
                    break;
                case "stagk":
                    appliesToKanji.Add(ReadText(reader));
                    break;
                case "stagr":
                    appliesToReadings.Add(ReadText(reader));
                    break;
            }
        }

        return new DictionarySenseDto
        {
            PartsOfSpeech = partsOfSpeech,
            Glosses = glosses,
            Misc = misc,
            Fields = fields,
            Dialects = dialects,
            Info = info,
            AppliesToKanji = appliesToKanji,
            AppliesToReadings = appliesToReadings
        };
    }

    /// <summary>
    /// Goes through the child elements of the current element, giving the name of each.
    /// </summary>
    private static IEnumerable<string> ReadChildren(XmlTextReader reader, string parent)
    {
        if (reader.IsEmptyElement)
        {
            yield break;
        }

        while (reader.Read() && !(reader.NodeType == XmlNodeType.EndElement && reader.Name == parent))
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                yield return reader.Name;
            }
        }
    }

    /// <summary>
    /// Reads the text of the current element, and moves to its end.
    /// </summary>
    private static string ReadText(XmlTextReader reader) => ReadContent(reader, useEntityNames: false);

    /// <summary>
    /// Reads the code of the current element, written as an entity such as <c>&amp;v1;</c>, and moves to its end.
    /// </summary>
    private static string ReadCode(XmlTextReader reader) => ReadContent(reader, useEntityNames: true);

    private static string ReadContent(XmlTextReader reader, bool useEntityNames)
    {
        if (reader.IsEmptyElement)
        {
            return string.Empty;
        }

        var name = reader.Name;
        var text = new StringBuilder();
        while (reader.Read() && !(reader.NodeType == XmlNodeType.EndElement && reader.Name == name))
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Text:
                case XmlNodeType.CDATA:
                case XmlNodeType.SignificantWhitespace:
                    text.Append(reader.Value);
                    break;
                case XmlNodeType.EntityReference:
                    text.Append(useEntityNames ? reader.Name : '&' + reader.Name + ';');
                    break;
            }
        }

        return text.ToString().Trim();
    }

    [GeneratedRegex(@"JMdict created:\s*(\d{4}-\d{2}-\d{2})")]
    private static partial Regex CreatedDateRegex();
}
