using System.Collections.Generic;
using MediaBrowser.Model.Dictionary;

namespace Jellyfin.Dictionary.Japanese;

/// <summary>
/// A form a word could be in before it was conjugated.
/// </summary>
/// <param name="Word">The word in that form.</param>
/// <param name="Types">The kinds of word it can be. A dictionary entry has to be one of them.</param>
/// <param name="Reasons">How it was conjugated, from that form outwards.</param>
internal sealed record Deinflection(string Word, WordTypes Types, IReadOnlyList<InflectionReason> Reasons);
