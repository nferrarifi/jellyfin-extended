using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using MediaBrowser.Model.Dictionary;
using Microsoft.Data.Sqlite;

namespace Jellyfin.Dictionary.Japanese;

/// <summary>
/// The dictionary's SQLite file, built from the JMdict file. It is only read once it is built.
/// </summary>
/// <remarks>
/// Each entry is kept as JSON, as it is sent. Its forms, written with kanji or kana, are kept with katakana
/// written as hiragana, so they can be found whichever way the text writes them.
/// </remarks>
internal sealed class DictionaryDatabase
{
    /// <summary>
    /// The key of the meta value that tells which source file and which version of this code built the file.
    /// </summary>
    public const string SourceKey = "source";

    /// <summary>
    /// The key of the meta value with the date of the dictionary's data.
    /// </summary>
    public const string DateKey = "date";

    /// <summary>
    /// The key of the meta value with the number of entries.
    /// </summary>
    public const string CountKey = "count";

    /// <summary>
    /// Leaves out empty lists, <c>false</c> and <c>null</c>, which most entries are full of. They are read back as
    /// the defaults of the properties.
    /// </summary>
    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { SkipEmptyLists } }
    };

    private readonly string _connectionString;

    /// <summary>
    /// Initializes a new instance of the <see cref="DictionaryDatabase"/> class, to read a built file.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    public DictionaryDatabase(string path)
    {
        _connectionString = GetReadConnectionString(path);
    }

    /// <summary>
    /// Builds the file from the dictionary's entries.
    /// </summary>
    /// <param name="path">The path of the file to create. It must not exist yet.</param>
    /// <param name="entries">The entries.</param>
    /// <param name="source">What the file is built from, saved as <see cref="SourceKey"/>.</param>
    /// <param name="getDate">Gets the date of the dictionary's data, once all entries are read.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static void Build(
        string path,
        IEnumerable<DictionaryEntryDto> entries,
        string source,
        Func<string?> getDate,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(getDate);

        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false
        }.ToString());
        connection.Open();

        Execute(
            connection,
            """
            PRAGMA journal_mode = OFF;
            PRAGMA synchronous = OFF;
            CREATE TABLE meta (key TEXT PRIMARY KEY, value TEXT NOT NULL);
            CREATE TABLE entries (id INTEGER PRIMARY KEY, types INTEGER NOT NULL, common INTEGER NOT NULL, json TEXT NOT NULL);
            CREATE TABLE forms (key TEXT NOT NULL, entry_id INTEGER NOT NULL, PRIMARY KEY (key, entry_id)) WITHOUT ROWID;
            """);

        var count = 0;
        using (var transaction = connection.BeginTransaction())
        {
            using var insertEntry = connection.CreateCommand();
            insertEntry.CommandText = "INSERT INTO entries (id, types, common, json) VALUES ($id, $types, $common, $json)";
            var entryId = insertEntry.Parameters.Add("$id", SqliteType.Integer);
            var entryTypes = insertEntry.Parameters.Add("$types", SqliteType.Integer);
            var entryCommon = insertEntry.Parameters.Add("$common", SqliteType.Integer);
            var entryJson = insertEntry.Parameters.Add("$json", SqliteType.Text);

            using var insertForm = connection.CreateCommand();
            insertForm.CommandText = "INSERT OR IGNORE INTO forms (key, entry_id) VALUES ($key, $entry)";
            var formKey = insertForm.Parameters.Add("$key", SqliteType.Text);
            var formEntry = insertForm.Parameters.Add("$entry", SqliteType.Integer);

            foreach (var entry in entries)
            {
                cancellationToken.ThrowIfCancellationRequested();

                entryId.Value = entry.Id;
                entryTypes.Value = (int)WordTypesExtensions.FromPartsOfSpeech(entry.Senses.SelectMany(s => s.PartsOfSpeech));
                entryCommon.Value = entry.IsCommon ? 1 : 0;
                entryJson.Value = JsonSerializer.Serialize(entry, _jsonOptions);
                insertEntry.ExecuteNonQuery();

                formEntry.Value = entry.Id;
                foreach (var text in entry.Kanji.Select(k => k.Text).Concat(entry.Readings.Select(r => r.Text)))
                {
                    formKey.Value = JapaneseText.ToHiragana(text);
                    insertForm.ExecuteNonQuery();
                }

                count++;
            }

            transaction.Commit();
        }

        using (var transaction = connection.BeginTransaction())
        {
            using var insertMeta = connection.CreateCommand();
            insertMeta.CommandText = "INSERT INTO meta (key, value) VALUES ($key, $value)";
            var key = insertMeta.Parameters.Add("$key", SqliteType.Text);
            var value = insertMeta.Parameters.Add("$value", SqliteType.Text);
            foreach (var (name, text) in new[]
            {
                (CountKey, count.ToString(CultureInfo.InvariantCulture)),
                (DateKey, getDate() ?? string.Empty),

                // Last, so a file that was not finished is never taken for a built one
                (SourceKey, source)
            })
            {
                key.Value = name;
                value.Value = text;
                insertMeta.ExecuteNonQuery();
            }

            transaction.Commit();
        }

        Execute(connection, "VACUUM;");
    }

    /// <summary>
    /// Reads the meta values of a built file.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <returns>The values, or <c>null</c> when there is no file or it is not a dictionary file.</returns>
    public static IReadOnlyDictionary<string, string>? ReadMeta(string path)
    {
        if (!System.IO.File.Exists(path))
        {
            return null;
        }

        try
        {
            using var connection = new SqliteConnection(GetReadConnectionString(path, pooling: false));
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT key, value FROM meta";
            using var reader = command.ExecuteReader();
            var meta = new Dictionary<string, string>(StringComparer.Ordinal);
            while (reader.Read())
            {
                meta[reader.GetString(0)] = reader.GetString(1);
            }

            return meta;
        }
        catch (SqliteException)
        {
            return null;
        }
    }

    /// <summary>
    /// Finds the entries that have forms, written with katakana as hiragana.
    /// </summary>
    /// <param name="keys">The forms.</param>
    /// <returns>The entries of each form that was found.</returns>
    [SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The query is fixed text and parameter names; the forms are passed as parameters.")]
    public Dictionary<string, List<DictionaryForm>> FindForms(IReadOnlyCollection<string> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);

        var result = new Dictionary<string, List<DictionaryForm>>(StringComparer.Ordinal);
        if (keys.Count == 0)
        {
            return result;
        }

        using var connection = Open();
        using var command = connection.CreateCommand();
        var sql = new StringBuilder("SELECT f.key, e.id, e.types, e.common FROM forms f JOIN entries e ON e.id = f.entry_id WHERE f.key IN (");
        AddParameters(command, sql, keys);
        command.CommandText = sql.Append(')').ToString();

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var key = reader.GetString(0);
            if (!result.TryGetValue(key, out var forms))
            {
                forms = [];
                result[key] = forms;
            }

            forms.Add(new DictionaryForm(reader.GetInt64(1), (WordTypes)reader.GetInt32(2), reader.GetInt32(3) != 0));
        }

        return result;
    }

    /// <summary>
    /// Gets entries.
    /// </summary>
    /// <param name="ids">The ids of the entries.</param>
    /// <returns>The entries that were found, in the order of their ids.</returns>
    [SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The query is fixed text and parameter names; the ids are passed as parameters.")]
    public List<DictionaryEntryDto> GetEntries(IReadOnlyCollection<long> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);

        var entries = new List<DictionaryEntryDto>(ids.Count);
        if (ids.Count == 0)
        {
            return entries;
        }

        using var connection = Open();
        using var command = connection.CreateCommand();
        var sql = new StringBuilder("SELECT json FROM entries WHERE id IN (");
        AddParameters(command, sql, ids);
        command.CommandText = sql.Append(") ORDER BY id").ToString();

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            if (JsonSerializer.Deserialize<DictionaryEntryDto>(reader.GetString(0), _jsonOptions) is { } entry)
            {
                entries.Add(entry);
            }
        }

        return entries;
    }

    private static void SkipEmptyLists(JsonTypeInfo typeInfo)
    {
        foreach (var property in typeInfo.Properties)
        {
            if (typeof(System.Collections.ICollection).IsAssignableFrom(property.PropertyType)
                || (property.PropertyType.IsGenericType && property.PropertyType.GetGenericTypeDefinition() == typeof(IReadOnlyList<>)))
            {
                property.ShouldSerialize = static (_, value) => value is not System.Collections.ICollection { Count: 0 };
            }
        }
    }

    private static string GetReadConnectionString(string path, bool pooling = true)
        => new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = pooling
        }.ToString();

    private static void AddParameters<T>(SqliteCommand command, StringBuilder sql, IEnumerable<T> values)
    {
        var index = 0;
        foreach (var value in values)
        {
            var name = "$p" + index.ToString(CultureInfo.InvariantCulture);
            sql.Append(index == 0 ? name : "," + name);
            command.Parameters.AddWithValue(name, value);
            index++;
        }
    }

    [SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Only used with the fixed text of the schema and of VACUUM.")]
    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }
}
