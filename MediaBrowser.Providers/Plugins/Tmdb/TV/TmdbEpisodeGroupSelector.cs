using System;
using System.Collections.Generic;
using System.Linq;
using TMDbLib.Objects.TvShows;

namespace MediaBrowser.Providers.Plugins.Tmdb.TV
{
    /// <summary>
    /// Decides whether a series' files are numbered the way TMDb lists its seasons and, when they are not,
    /// which of the series' TMDb episode groups numbers them instead.
    /// </summary>
    internal static class TmdbEpisodeGroupSelector
    {
        // Group types from the most to the least likely to number seasons the way files are usually named.
        // Production and TV groups are the seasons a show was made and broadcast in; story arcs are fan
        // groupings that may happen to share their layout. Types TMDb adds later rank last.
        private static readonly TvGroupType[] _typePreference =
        [
            TvGroupType.Production,
            TvGroupType.TV,
            TvGroupType.Digital,
            TvGroupType.OriginalAirDate,
            TvGroupType.DVD,
            TvGroupType.Absolute,
            TvGroupType.StoryArc
        ];

        /// <summary>
        /// Determines whether every local episode exists in a season layout.
        /// </summary>
        /// <param name="localEpisodes">The season and episode numbers of the local files, specials excluded.</param>
        /// <param name="layout">The number of episodes in each season, keyed by season number.</param>
        /// <returns><c>true</c> if every local episode falls within a listed season.</returns>
        internal static bool Fits(IEnumerable<(int Season, int Episode)> localEpisodes, IReadOnlyDictionary<int, int> layout)
        {
            return localEpisodes.All(e => layout.TryGetValue(e.Season, out var count) && e.Episode >= 1 && e.Episode <= count);
        }

        /// <summary>
        /// Chooses the episode group that numbers the local episodes.
        /// </summary>
        /// <remarks>
        /// Only groups every local episode fits are considered, and of those only the ones of the most
        /// preferred type (production first, story arc last). When several of that type fit, they must agree
        /// on the layout of their regular seasons, so that whichever is chosen numbers the files the same way;
        /// the one listing the most episodes (usually the one that also has the specials) is chosen, and equal
        /// totals keep TMDb's order. Groups of that type that fit but disagree make the choice ambiguous, and
        /// nothing is chosen.
        /// </remarks>
        /// <param name="localEpisodes">The season and episode numbers of the local files, specials excluded.</param>
        /// <param name="candidates">The series' episode groups in TMDb's order, with each group's type and season layout.</param>
        /// <returns>The id of the chosen group, or <c>null</c> if none fits or the fitting groups disagree.</returns>
        internal static string? ChooseGroup(
            IReadOnlyCollection<(int Season, int Episode)> localEpisodes,
            IEnumerable<(string Id, TvGroupType Type, IReadOnlyDictionary<int, int> Layout)> candidates)
        {
            if (localEpisodes.Count == 0)
            {
                return null;
            }

            var fitting = candidates.Where(c => Fits(localEpisodes, c.Layout)).ToList();
            if (fitting.Count == 0)
            {
                return null;
            }

            var bestRank = fitting.Min(c => TypeRank(c.Type));
            var preferred = fitting.Where(c => TypeRank(c.Type) == bestRank).ToList();

            var regularLayout = RegularSeasons(preferred[0].Layout);
            if (preferred.Skip(1).Any(c => !RegularSeasons(c.Layout).SequenceEqual(regularLayout)))
            {
                return null;
            }

            // OrderByDescending is stable, so equal totals keep TMDb's order.
            return preferred.OrderByDescending(c => c.Layout.Values.Sum()).First().Id;
        }

        private static int TypeRank(TvGroupType type)
        {
            var rank = Array.IndexOf(_typePreference, type);
            return rank < 0 ? _typePreference.Length : rank;
        }

        private static List<KeyValuePair<int, int>> RegularSeasons(IReadOnlyDictionary<int, int> layout)
            => layout.Where(s => s.Key > 0).OrderBy(s => s.Key).ToList();
    }
}
