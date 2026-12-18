using System;
using System.Collections.Generic;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Providers;

namespace MediaBrowser.Controller.Providers;

/// <summary>
/// The outcome of a lookup that could not tell several catalog entries apart.
/// </summary>
public class MatchAmbiguity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MatchAmbiguity"/> class.
    /// </summary>
    /// <param name="reason">Why the lookup was ambiguous.</param>
    /// <param name="candidates">The entries that could not be told apart, best first.</param>
    public MatchAmbiguity(MatchSuggestionReason reason, IReadOnlyList<RemoteSearchResult> candidates)
    {
        Reason = reason;
        Candidates = candidates ?? Array.Empty<RemoteSearchResult>();
    }

    /// <summary>
    /// Gets why the lookup was ambiguous.
    /// </summary>
    public MatchSuggestionReason Reason { get; }

    /// <summary>
    /// Gets the entries that could not be told apart, best first.
    /// </summary>
    public IReadOnlyList<RemoteSearchResult> Candidates { get; }
}
