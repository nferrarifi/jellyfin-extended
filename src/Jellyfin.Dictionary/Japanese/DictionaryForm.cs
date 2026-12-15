namespace Jellyfin.Dictionary.Japanese;

/// <summary>
/// A form of a word in the dictionary, and the entry it belongs to.
/// </summary>
/// <param name="EntryId">The id of the entry.</param>
/// <param name="Types">The kinds of word the entry is, from its parts of speech.</param>
/// <param name="IsCommon">Whether the entry is a common word.</param>
internal sealed record DictionaryForm(long EntryId, WordTypes Types, bool IsCommon);
