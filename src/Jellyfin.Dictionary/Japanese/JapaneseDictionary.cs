using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Dictionary;
using MediaBrowser.Model.Dictionary;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Dictionary.Japanese;

/// <summary>
/// The Japanese to English dictionary, made from the JMdict file that ships with the server.
/// </summary>
/// <remarks>
/// The file is turned into a database the first time the server starts with it, which takes a little while.
/// <see cref="Load"/> does that, and the dictionary is used from the database after.
/// </remarks>
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "A dictionary of words, not a collection type.")]
public sealed class JapaneseDictionary : IJapaneseDictionary
{
    /// <summary>
    /// The configuration key for another JMdict file, compressed or not, such as a small one for tests.
    /// </summary>
    public const string SourcePathKey = "dictionary:japanese:source";

    /// <summary>
    /// The version of how the database is built. Changing it rebuilds the database.
    /// </summary>
    private const string FormatVersion = "2";

    /// <summary>
    /// The longest word to look for, in characters.
    /// </summary>
    private const int MaxWordLength = 36;

    /// <summary>
    /// The most words to give for one place in a text.
    /// </summary>
    private const int MaxWordsPerPlace = 8;

    private const string Attribution = "JMdict, by the Electronic Dictionary Research and Development Group (EDRDG), "
        + "under the Creative Commons Attribution-ShareAlike 4.0 licence.";

    private const string AttributionUrl = "https://www.edrdg.org/wiki/index.php/JMdict-EDICT_Dictionary_Project";

    private readonly ILogger<JapaneseDictionary> _logger;
    private readonly string _sourcePath;
    private readonly string _databasePath;
    private readonly Lock _loadLock = new();
    private volatile DictionaryStatus _status;
    private volatile Loaded? _loaded;

    /// <summary>
    /// Initializes a new instance of the <see cref="JapaneseDictionary"/> class.
    /// </summary>
    /// <param name="applicationPaths">The application paths, for where the database is kept.</param>
    /// <param name="configuration">The configuration, which can name another JMdict file.</param>
    /// <param name="logger">The logger.</param>
    public JapaneseDictionary(IApplicationPaths applicationPaths, IConfiguration configuration, ILogger<JapaneseDictionary> logger)
        : this(
            configuration?[SourcePathKey] is { Length: > 0 } source ? source : Path.Combine(AppContext.BaseDirectory, "Dictionary", "JMdict_e.gz"),
            Path.Combine(applicationPaths?.DataPath ?? throw new ArgumentNullException(nameof(applicationPaths)), "dictionary", "jmdict.db"),
            logger)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="JapaneseDictionary"/> class.
    /// </summary>
    /// <param name="sourcePath">The JMdict file, compressed with gzip or not.</param>
    /// <param name="databasePath">Where to keep the database.</param>
    /// <param name="logger">The logger.</param>
    internal JapaneseDictionary(string sourcePath, string databasePath, ILogger<JapaneseDictionary> logger)
    {
        _sourcePath = sourcePath;
        _databasePath = databasePath;
        _logger = logger;
        _status = File.Exists(sourcePath) ? DictionaryStatus.Loading : DictionaryStatus.Unavailable;
    }

    /// <inheritdoc />
    public DictionaryStatus Status => _status;

    /// <summary>
    /// Makes the dictionary ready to use, building its database when it was not built from this file yet.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    public void Load(CancellationToken cancellationToken)
    {
        lock (_loadLock)
        {
            if (_loaded is not null)
            {
                return;
            }

            if (!File.Exists(_sourcePath))
            {
                _logger.LogWarning("The Japanese dictionary is not available, as {Path} was not found", _sourcePath);
                _status = DictionaryStatus.Unavailable;
                return;
            }

            _status = DictionaryStatus.Loading;
            try
            {
                var source = GetSourceId();
                var meta = DictionaryDatabase.ReadMeta(_databasePath);
                if (meta is null || !meta.TryGetValue(DictionaryDatabase.SourceKey, out var builtFrom) || builtFrom != source)
                {
                    Build(source, cancellationToken);
                    meta = DictionaryDatabase.ReadMeta(_databasePath)
                        ?? throw new InvalidDataException("The dictionary database could not be read after it was built.");
                }

                _loaded = new Loaded(
                    new DictionaryDatabase(_databasePath),
                    int.TryParse(meta.GetValueOrDefault(DictionaryDatabase.CountKey), CultureInfo.InvariantCulture, out var count) ? count : 0,
                    meta.GetValueOrDefault(DictionaryDatabase.DateKey) is { Length: > 0 } date ? date : null);
                _status = DictionaryStatus.Ready;
            }
            catch (OperationCanceledException)
            {
                _status = DictionaryStatus.Unavailable;
                throw;
            }
#pragma warning disable CA1031 // Do not catch general exception types
            catch (Exception ex)
#pragma warning restore CA1031
            {
                // Any failure only turns the dictionary off. It runs in a background service, where an uncaught
                // exception would stop the whole server.
                _logger.LogError(ex, "The Japanese dictionary could not be prepared from {Path}", _sourcePath);
                _status = DictionaryStatus.Failed;
            }
        }
    }

    /// <inheritdoc />
    public DictionaryInfoDto GetInfo()
    {
        var loaded = _loaded;
        return new DictionaryInfoDto
        {
            Status = _status,
            EntryCount = loaded?.EntryCount ?? 0,
            DataDate = loaded?.DataDate,
            Attribution = Attribution,
            AttributionUrl = AttributionUrl
        };
    }

    /// <inheritdoc />
    public DictionaryLookupResultDto Lookup(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var loaded = _loaded;
        if (loaded is null)
        {
            return new DictionaryLookupResultDto { Status = _status };
        }

        var matches = new List<DictionaryMatchDto>();
        var entryIds = new HashSet<long>();
        for (var offset = 0; offset < text.Length; offset++)
        {
            var length = JapaneseText.GetJapaneseRunLength(text, offset, MaxWordLength);
            if (length == 0)
            {
                continue;
            }

            var words = FindWords(loaded.Database, text.Substring(offset, length));
            if (words.Count == 0)
            {
                continue;
            }

            matches.Add(new DictionaryMatchDto { Offset = offset, Length = words[0].Length, Words = words });
            entryIds.UnionWith(words.Select(w => w.EntryId));
        }

        return new DictionaryLookupResultDto
        {
            Status = DictionaryStatus.Ready,
            Matches = matches,
            Entries = loaded.Database.GetEntries(entryIds)
        };
    }

    /// <summary>
    /// Finds the words at the start of a text: the longest first, then the common ones, then the ones that needed
    /// fewer conjugations to be undone.
    /// </summary>
    private static List<DictionaryWordMatchDto> FindWords(DictionaryDatabase database, string text)
    {
        var candidates = new List<(int Length, Deinflection Form, string Key)>();
        for (var length = text.Length; length > 0; length--)
        {
            // No word ends with a joiner such as 、
            if (JapaneseText.IsJoiner(text[length - 1]))
            {
                continue;
            }

            foreach (var form in Deinflector.Deinflect(text[..length]))
            {
                candidates.Add((length, form, JapaneseText.ToHiragana(form.Word)));
            }
        }

        var found = database.FindForms(candidates.Select(c => c.Key).Distinct(StringComparer.Ordinal).ToArray());
        var seen = new HashSet<long>();
        var words = new List<(DictionaryWordMatchDto Word, bool IsCommon)>();
        foreach (var (length, form, key) in candidates)
        {
            if (!found.TryGetValue(key, out var entries))
            {
                continue;
            }

            foreach (var entry in entries)
            {
                // A conjugated form has to come from a word that conjugates that way
                if (form.Types != WordTypes.Any && (entry.Types & form.Types) == 0)
                {
                    continue;
                }

                if (seen.Add(entry.EntryId))
                {
                    words.Add((
                        new DictionaryWordMatchDto
                        {
                            EntryId = entry.EntryId,
                            Length = length,
                            DictionaryForm = form.Word,
                            Inflections = form.Reasons
                        },
                        entry.IsCommon));
                }
            }
        }

        return words
            .OrderByDescending(w => w.Word.Length)
            .ThenByDescending(w => w.IsCommon)
            .ThenBy(w => w.Word.Inflections.Count)
            .Take(MaxWordsPerPlace)
            .Select(w => w.Word)
            .ToList();
    }

    /// <summary>
    /// Gets what identifies the source file and how it is turned into a database, so a change to either rebuilds it.
    /// </summary>
    private string GetSourceId()
    {
        using var stream = File.OpenRead(_sourcePath);
        return Convert.ToHexString(SHA256.HashData(stream)) + "/" + FormatVersion;
    }

    private void Build(string source, CancellationToken cancellationToken)
    {
        _logger.LogInformation("Preparing the Japanese dictionary from {Path}. This takes a little while, once.", _sourcePath);
        var stopwatch = Stopwatch.StartNew();

        Directory.CreateDirectory(Path.GetDirectoryName(_databasePath)!);
        var temporaryPath = _databasePath + ".tmp";
        File.Delete(temporaryPath);

        try
        {
            using (var stream = OpenSource())
            {
                var parser = new JmdictParser();
                DictionaryDatabase.Build(temporaryPath, parser.Parse(stream, cancellationToken), source, () => parser.DataDate, cancellationToken);
            }

            // Connections to an older file would keep it open
            SqliteConnection.ClearAllPools();
            File.Move(temporaryPath, _databasePath, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }

        _logger.LogInformation("The Japanese dictionary was prepared in {Seconds:F1} seconds", stopwatch.Elapsed.TotalSeconds);
    }

    private Stream OpenSource()
    {
        var file = File.OpenRead(_sourcePath);
        return _sourcePath.EndsWith(".gz", StringComparison.OrdinalIgnoreCase)
            ? new GZipStream(file, CompressionMode.Decompress)
            : file;
    }

    /// <summary>
    /// The dictionary once it is ready.
    /// </summary>
    private sealed record Loaded(DictionaryDatabase Database, int EntryCount, string? DataDate);
}
