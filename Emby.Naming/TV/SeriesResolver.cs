using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using Emby.Naming.Common;

namespace Emby.Naming.TV
{
    /// <summary>
    /// Used to resolve information about series from path.
    /// </summary>
    public static partial class SeriesResolver
    {
        /// <summary>
        /// Regex that matches a run of dots or underscores that separates two words, where a word is
        /// at least 2 characters long. Used for removing separators between words, i.e turns
        /// "The_show" into "The show" while preserving acronyms like "S.H.O.W", whose single letters
        /// are a word on neither side. Whitespace bounds a word too, so the dot in
        /// "Marvel's Agents of S.H.I.E.L.D." is read against the "S" beside it rather than against
        /// the whole run of words before it.
        /// </summary>
        [GeneratedRegex(@"(?<=[^\s\._]{2})[\._]+|[\._]+(?=[^\s\._]{2})")]
        private static partial Regex SeriesNameRegex();

        /// <summary>
        /// Regex that matches titles with year in parentheses. Captures the title (which may be
        /// numeric) before the year, i.e. turns "1923 (2022)" into "1923".
        /// </summary>
        [GeneratedRegex(@"(?<title>.+?)\s*\((?<year>[0-9]{4})\)")]
        private static partial Regex TitleWithYearRegex();

        [GeneratedRegex(@"^\[[^\[\]]+\][\s_]+|(?:\s*\[(?:\d{3,4}[pi]\b[^\[\]]*|(?:x26[45]|h\.?26[45]|HEVC|AVC|AV1|\d{1,2}-?bit|Dual[ -]Audio|MultiSubs?|[A-F0-9]{8})|[A-Za-z]+id=[^\[\]]+)\])+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex ReleaseTagsRegex();

        /// <summary>
        /// Regex that matches every bracketed group at the end of a name, whatever it holds, i.e.
        /// "[1080p][Multiple Subtitle]" in "Show [1080p][Multiple Subtitle]".
        /// </summary>
        [GeneratedRegex(@"(?:\s*\[[^\[\]]*\])+$", RegexOptions.CultureInvariant)]
        private static partial Regex TrailingBracketGroupsRegex();

        [GeneratedRegex(@"[\s._-]+(?:(?<number>\d{1,3})(?:st|nd|rd|th)[\s._-]+Season|Season[\s._-]+(?<number>\d{1,3}))$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex TextSeasonSuffixRegex();

        internal static string CleanReleaseTitle(string name)
            => ReleaseTagsRegex().Replace(name, string.Empty).Trim();

        internal static string StripTrailingBracketGroups(string name)
            => TrailingBracketGroupsRegex().Replace(name, string.Empty).Trim();

        internal static (string Title, int? SeasonNumber) SplitSeasonSuffix(string title)
        {
            var match = TextSeasonSuffixRegex().Match(title);
            return match.Success
                ? (title[..match.Index], int.Parse(match.Groups["number"].ValueSpan, CultureInfo.InvariantCulture))
                : (title, null);
        }

        /// <summary>
        /// Resolves a flat series folder's lookup title and any explicit season marker.
        /// </summary>
        /// <param name="options">Naming options.</param>
        /// <param name="path">Path to the folder.</param>
        /// <returns>The cleaned series information and season number.</returns>
        public static (SeriesInfo Series, int? SeasonNumber) ResolveFlatFolder(NamingOptions options, string path)
        {
            var (title, season) = SplitSeasonSuffix(CleanReleaseTitle(Path.GetFileName(path)));
            var series = Resolve(options, title);
            return (new SeriesInfo(path) { Name = series.Name, Year = series.Year }, season ?? SeasonPathParser.Parse(path, null, false, false).SeasonNumber);
        }

        /// <summary>
        /// Resolves a flat series folder's lookup title with every bracketed group at the end of
        /// its name removed, whatever the groups hold. <see cref="ResolveFlatFolder"/> only removes
        /// the release tags it knows, so this is a second try for when its title finds nothing.
        /// </summary>
        /// <param name="options">Naming options.</param>
        /// <param name="path">Path to the folder.</param>
        /// <returns>
        /// The cleaned series information and season number, or <c>null</c> when the title is
        /// empty or the same as the one <see cref="ResolveFlatFolder"/> resolves.
        /// </returns>
        public static (SeriesInfo Series, int? SeasonNumber)? ResolveFlatFolderFallback(NamingOptions options, string path)
        {
            var (primary, _) = ResolveFlatFolder(options, path);
            var (title, season) = SplitSeasonSuffix(StripTrailingBracketGroups(CleanReleaseTitle(Path.GetFileName(path))));
            var series = Resolve(options, title);
            if (string.IsNullOrWhiteSpace(series.Name) || string.Equals(series.Name, primary.Name, StringComparison.Ordinal))
            {
                return null;
            }

            return (new SeriesInfo(path) { Name = series.Name, Year = series.Year }, season);
        }

        /// <summary>
        /// Resolve information about series from path.
        /// </summary>
        /// <param name="options"><see cref="NamingOptions"/> object passed to <see cref="SeriesPathParser"/>.</param>
        /// <param name="path">Path to series.</param>
        /// <returns>SeriesInfo.</returns>
        public static SeriesInfo Resolve(NamingOptions options, string path)
        {
            string seriesName = Path.GetFileName(path);

            // First check if the filename matches a title with year pattern (handles numeric titles)
            if (!string.IsNullOrEmpty(seriesName))
            {
                var titleWithYearMatch = TitleWithYearRegex().Match(seriesName);
                if (titleWithYearMatch.Success)
                {
                    seriesName = titleWithYearMatch.Groups["title"].Value.Trim();
                    return new SeriesInfo(path)
                    {
                        Name = seriesName,
                        Year = int.TryParse(titleWithYearMatch.Groups["year"].ValueSpan, out var year) ? year : null
                    };
                }
            }

            SeriesPathParserResult result = SeriesPathParser.Parse(options, path);
            if (result.Success)
            {
                if (!string.IsNullOrEmpty(result.SeriesName))
                {
                    seriesName = result.SeriesName;
                }
            }

            if (!string.IsNullOrEmpty(seriesName))
            {
                seriesName = SeriesNameRegex().Replace(seriesName, " ").Trim();
            }

            return new SeriesInfo(path)
            {
                Name = seriesName
            };
        }
    }
}
