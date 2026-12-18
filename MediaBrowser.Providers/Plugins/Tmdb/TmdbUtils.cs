using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Jellyfin.Data.Enums;
using Jellyfin.Extensions;
using MediaBrowser.Model.Entities;
using TMDbLib.Objects.General;
using TMDbLib.Objects.Search;
using TMDbLib.Objects.TvShows;
using PersonInfo = MediaBrowser.Controller.Entities.PersonInfo;

namespace MediaBrowser.Providers.Plugins.Tmdb
{
    /// <summary>
    /// Utilities for the TMDb provider.
    /// </summary>
    public static partial class TmdbUtils
    {
        /// <summary>
        /// URL of the TMDb instance to use.
        /// </summary>
        public const string BaseTmdbUrl = "https://www.themoviedb.org/";

        /// <summary>
        /// Name of the provider.
        /// </summary>
        public const string ProviderName = "TheMovieDb";

        /// <summary>
        /// API key to use when performing an API call.
        /// </summary>
        public const string ApiKey = "4219e299c89411838049ab0dab19ebd5";

        // How far a TMDb runtime may be from the file's and still count as the same movie:
        // the larger of 5 minutes and 10% of the file, which allows for credits and regional cuts.
        private const double MinRuntimeToleranceMinutes = 5;
        private const double RuntimeToleranceFraction = 0.1;

        // A title match wins on votes alone only with at least this many votes,
        // and at least this many times the votes of the next candidate.
        private const int MinDominantVoteCount = 20;
        private const int DominantVoteFactor = 10;

        /// <summary>
        /// The image size representing the unscaled image as served by TMDb.
        /// </summary>
        public const string OriginalImageSize = "original";

        private const int TitleExactScore = 8;
        private const int TitlePrefixScore = 4;

        // A title found only as the original one is a weaker match than the title shown in the user's language:
        // a remake that keeps the original name of the show it adapts is otherwise as good a match as that show.
        private const int OriginalTitleDiscount = 1;
        private const int YearScore = 2;

        /// <summary>
        /// The crew types to keep.
        /// </summary>
        public static readonly string[] WantedCrewTypes =
        {
            PersonType.Director,
            PersonType.Writer,
            PersonType.Producer
        };

        /// <summary>
        /// The crew kinds to keep.
        /// </summary>
        public static readonly PersonKind[] WantedCrewKinds =
        {
            PersonKind.Director,
            PersonKind.Writer,
            PersonKind.Producer
        };

        /// <summary>
        /// Writing jobs to keep.
        /// </summary>
        private static readonly FrozenSet<string> _writerJobs = new[]
        {
            "writer",
            "screenplay",
            "novel"
        }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Everything that is not a letter, a number or a combining mark separates two search terms. The
        /// interpunct is kept because TMDb uses it inside titles such as "WALL·E", where it matches better
        /// than a space does.
        /// </summary>
        [GeneratedRegex(@"[^\p{L}\p{N}\p{M}·]+")]
        private static partial Regex NonSearchTermRegex();

        /// <summary>
        /// As <see cref="NonSearchTermRegex"/>, but the interpunct is a separator too, so a "WALL-E" folder
        /// and the "WALL·E" title TMDb returns compare equal.
        /// </summary>
        [GeneratedRegex(@"[^\p{L}\p{N}\p{M}]+")]
        private static partial Regex NonComparableRegex();

        // A release pack can number both ends of a filename. Require a separate subtitle before
        // removing the numbers, so titles such as "12 Angry Men" and "Catch-22" retain theirs.
        [GeneratedRegex(@"^\s*[0-9]{2}(?:\.[0-9]+)?\s+(?<title>.+?\s+-\s+.+?)-[0-9]{1,3}\s*$")]
        private static partial Regex NumberedMovieReleaseRegex();

        [GeneratedRegex(@"\s+(?:(?:chapter|film|movie|part)\s+)?[0-9]{1,2}\s*[:\-–—]\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex MovieChapterSeparatorRegex();

        /// <summary>
        /// Gets the TMDb id of an item, if it has one TMDb can be queried with.
        /// </summary>
        /// <param name="instance">The item.</param>
        /// <param name="tmdbId">The TMDb id.</param>
        /// <returns><c>true</c> if the item has a usable TMDb id; otherwise, <c>false</c>.</returns>
        public static bool TryGetTmdbId(this IHasProviderIds instance, out int tmdbId)
        {
            instance.TryGetProviderId(MetadataProvider.Tmdb, out var value);

            return TryParseTmdbId(value, out tmdbId);
        }

        /// <summary>
        /// Parses a TMDb id.
        /// </summary>
        /// <param name="value">The stored id.</param>
        /// <param name="tmdbId">The TMDb id.</param>
        /// <returns><c>true</c> if the value is a usable TMDb id; otherwise, <c>false</c>.</returns>
        public static bool TryParseTmdbId(string? value, out int tmdbId)
        {
            // Another provider can have filed one of its own ids under the TMDb key, e.g. an IMDb person
            // id. Reporting that as "no id" lets the caller fall back to a search and repair the id,
            // instead of throwing on every refresh of the item.
            return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out tmdbId) && tmdbId > 0;
        }

        /// <summary>
        /// Sets a numeric external id reported by TMDb, skipping the zero TMDb sends for "no id".
        /// </summary>
        /// <param name="instance">The item.</param>
        /// <param name="provider">The provider the id belongs to.</param>
        /// <param name="value">The id.</param>
        /// <returns><c>true</c> if the id was set; otherwise, <c>false</c>.</returns>
        public static bool TrySetProviderId(this IHasProviderIds instance, MetadataProvider provider, int? value)
            => value > 0 && instance.TrySetProviderId(provider, value.Value.ToString(CultureInfo.InvariantCulture));

        /// <summary>
        /// Cleans the name according to TMDb requirements.
        /// </summary>
        /// <param name="name">The name of the entity.</param>
        /// <returns>The cleaned name.</returns>
        public static string CleanName(string name)
        {
            // TMDb expects a space separated list of words make sure that is the case
            return NonSearchTermRegex().Replace(name, " ").Trim();
        }

        /// <summary>
        /// Reduces a title to the form used to compare a local name against a TMDb search result.
        /// </summary>
        /// <param name="title">The title to normalize.</param>
        /// <returns>The normalized title, or an empty string if there was nothing to normalize.</returns>
        public static string NormalizeTitle(string? title)
        {
            return string.IsNullOrEmpty(title)
                ? string.Empty
                : NonComparableRegex().Replace(title, " ").Trim().ToLowerInvariant();
        }

        internal static string GetMovieFallbackSearchName(string name)
        {
            var release = NumberedMovieReleaseRegex().Match(name);
            return CleanName(release.Success ? release.Groups["title"].Value : name);
        }

        internal static bool MatchesMovieTitle(string normalizedName, string? title)
            => normalizedName.Length > 0 && normalizedName == NormalizeTitle(title?.RemoveDiacritics());

        internal static bool MatchesMovieAlternativeTitle(string normalizedName, string? title)
        {
            return title is not null && (MatchesMovieTitle(normalizedName, title)
                || MatchesMovieTitle(normalizedName, MovieChapterSeparatorRegex().Replace(title, " ")));
        }

        /// <summary>
        /// Chooses between several TMDb movies whose title matches the local name exactly.
        /// </summary>
        /// <remarks>
        /// The file's runtime is used first: a candidate whose known runtime is far from the file's is ruled out.
        /// A single candidate with a matching runtime is picked when no candidate of unknown runtime remains.
        /// Otherwise the remaining candidates are compared by vote count, and one is picked only when it has far
        /// more votes than every other, as with a well-known film and obscure entries that share its title.
        /// </remarks>
        /// <param name="candidates">The title matches, with the runtime in minutes where it was looked up.</param>
        /// <param name="fileRuntime">The runtime of the local file, or <c>null</c> if it is unknown.</param>
        /// <returns>The TMDb id of the chosen movie, or 0 if the candidates cannot be told apart.</returns>
        internal static int PickMovieTitleMatch(IReadOnlyList<MovieTitleCandidate> candidates, TimeSpan? fileRuntime)
        {
            if (candidates.Count <= 1)
            {
                return candidates.Count == 1 ? candidates[0].Id : 0;
            }

            IReadOnlyList<MovieTitleCandidate> pool = candidates;
            if (fileRuntime is { } runtime && runtime > TimeSpan.Zero)
            {
                var toleranceMinutes = Math.Max(MinRuntimeToleranceMinutes, runtime.TotalMinutes * RuntimeToleranceFraction);
                bool IsConfirmed(MovieTitleCandidate candidate)
                    => candidate.RuntimeMinutes > 0 && Math.Abs(candidate.RuntimeMinutes.Value - runtime.TotalMinutes) <= toleranceMinutes;

                // Keep candidates whose runtime agrees with the file, and those whose runtime TMDb does not know.
                pool = candidates.Where(c => c.RuntimeMinutes is not > 0 || IsConfirmed(c)).ToArray();
                if (pool.Count == 1 && IsConfirmed(pool[0]))
                {
                    return pool[0].Id;
                }
            }

            if (pool.Count == 0)
            {
                return 0;
            }

            var byVotes = pool.OrderByDescending(c => c.VoteCount).ToArray();
            var runnerUpVotes = byVotes.Length > 1 ? byVotes[1].VoteCount : 0;
            return byVotes[0].VoteCount >= Math.Max(MinDominantVoteCount, runnerUpVotes * DominantVoteFactor)
                ? byVotes[0].Id
                : 0;
        }

        /// <summary>
        /// Picks the movie search result that best matches the name and year an item was looked up by.
        /// </summary>
        /// <param name="results">The search results, in the order TMDb returned them.</param>
        /// <param name="name">The parsed name of the local item.</param>
        /// <param name="year">The year of the local item, or 0 if it is unknown.</param>
        /// <returns>The best match, or <c>null</c> if there were no results.</returns>
        public static SearchMovie? FindBestMatch(IReadOnlyList<SearchMovie>? results, string? name, int year)
        {
            return FindBestMatch(
                results,
                name,
                year,
                static movie => movie.Title,
                static movie => movie.OriginalTitle,
                static movie => movie.ReleaseDate);
        }

        /// <summary>
        /// Picks the series search result that best matches the name and year an item was looked up by.
        /// </summary>
        /// <param name="results">The search results, in the order TMDb returned them.</param>
        /// <param name="name">The parsed name of the local item.</param>
        /// <param name="year">The year of the local item, or 0 if it is unknown.</param>
        /// <returns>The best match, or <c>null</c> if there were no results.</returns>
        public static SearchTv? FindBestMatch(IReadOnlyList<SearchTv>? results, string? name, int year)
        {
            return FindBestMatch(
                results,
                name,
                year,
                static series => series.Name,
                static series => series.OriginalName,
                static series => series.FirstAirDate);
        }

        /// <summary>
        /// Picks the search result that best matches the name and year an item was looked up by.
        /// </summary>
        /// <remarks>
        /// TMDb's year parameter only nudges relevance, it does not filter, so the first hit is regularly a
        /// different film or show that happens to share the title - searching for "Mulan" with year 2020
        /// returns the 1998 film first. A title that matches outranks one that does not, and the year only
        /// separates candidates that are otherwise equally good. When nothing matches at all TMDb's own
        /// ordering is kept, so a name that needs fuzzy matching, such as "A Christmas No. 1" for
        /// "A Christmas Number One", still resolves.
        /// </remarks>
        private static T? FindBestMatch<T>(
            IReadOnlyList<T>? results,
            string? name,
            int year,
            Func<T, string?> titleSelector,
            Func<T, string?> originalTitleSelector,
            Func<T, DateTime?> releaseDateSelector)
            where T : class
        {
            var top = FindTopMatches(results, name, year, titleSelector, originalTitleSelector, releaseDateSelector);
            return top.Count == 0 ? null : top[0];
        }

        /// <summary>
        /// Picks the series search results that match the name and year an item was looked up by equally well.
        /// </summary>
        /// <param name="results">The search results, in the order TMDb returned them.</param>
        /// <param name="name">The parsed name of the local item.</param>
        /// <param name="year">The year of the local item, or 0 if it is unknown.</param>
        /// <returns>
        /// The best matches in the order TMDb returned them, which is one when a result stands out and several when
        /// they tie. When nothing matches at all, only TMDb's first result is returned, as that is not a tie.
        /// </returns>
        public static IReadOnlyList<SearchTv> FindTopMatches(IReadOnlyList<SearchTv>? results, string? name, int year)
        {
            return FindTopMatches(
                results,
                name,
                year,
                static series => series.Name,
                static series => series.OriginalName,
                static series => series.FirstAirDate);
        }

        private static IReadOnlyList<T> FindTopMatches<T>(
            IReadOnlyList<T>? results,
            string? name,
            int year,
            Func<T, string?> titleSelector,
            Func<T, string?> originalTitleSelector,
            Func<T, DateTime?> releaseDateSelector)
            where T : class
        {
            if (results is null || results.Count == 0)
            {
                return [];
            }

            var normalizedName = NormalizeTitle(name);
            if (normalizedName.Length == 0)
            {
                return [results[0]];
            }

            var best = new List<T>();
            var bestScore = 0;

            foreach (var result in results)
            {
                var score = Math.Max(
                        ScoreTitle(normalizedName, titleSelector(result)),
                        ScoreTitle(normalizedName, originalTitleSelector(result)) - OriginalTitleDiscount)
                    + ScoreYear(year, releaseDateSelector(result)?.Year);

                if (score > bestScore)
                {
                    bestScore = score;
                    best.Clear();
                    best.Add(result);
                }
                else if (score == bestScore && score > 0)
                {
                    best.Add(result);
                }
            }

            // Nothing matched, so TMDb's own ordering is kept
            return best.Count == 0 ? [results[0]] : best;
        }

        /// <summary>
        /// Narrows series that matched a name equally well down with what the local files and the user's settings say.
        /// </summary>
        /// <remarks>
        /// A series is ruled out when the local files have a season it does not list, or an episode past the end of
        /// one of its seasons. The ones left are ordered by whether TMDb lists the user's country as an origin of the
        /// series, then by how many seasons have exactly as many episodes as the local files. These are only
        /// preferences: more than one series left means the files cannot tell them apart.
        /// </remarks>
        /// <param name="ties">The series, in the order TMDb returned them.</param>
        /// <param name="localSeasons">The local seasons by number, or <c>null</c> when there are none to compare.</param>
        /// <param name="countryCode">The user's metadata country, or <c>null</c>.</param>
        /// <returns>The series that can still match, best first. When all were ruled out, all of them in the same order.</returns>
        internal static IReadOnlyList<SeriesTie> NarrowSeriesTies(
            IReadOnlyList<SeriesTie> ties,
            IReadOnlyDictionary<int, LocalSeason>? localSeasons,
            string? countryCode)
        {
            ArgumentNullException.ThrowIfNull(ties);

            var regularSeasons = localSeasons?.Where(season => season.Key > 0).ToArray() ?? [];

            bool Fits(SeriesTie tie)
            {
                if (tie.SeasonEpisodeCounts is not { Count: > 0 } counts)
                {
                    return true;
                }

                return regularSeasons.All(season => counts.TryGetValue(season.Key, out var count) && season.Value.HighestEpisode <= count);
            }

            int CountryRank(SeriesTie tie)
                => !string.IsNullOrEmpty(countryCode)
                    && tie.Result.OriginCountry?.Contains(countryCode, StringComparer.OrdinalIgnoreCase) == true ? 0 : 1;

            int ExactSeasons(SeriesTie tie)
                => tie.SeasonEpisodeCounts is null
                    ? 0
                    : regularSeasons.Count(season => tie.SeasonEpisodeCounts.TryGetValue(season.Key, out var count) && count == season.Value.Count);

            var fitting = ties.Where(Fits).ToArray();
            var pool = fitting.Length == 0 ? ties : fitting;

            // OrderBy is stable, so TMDb's order settles what is left
            return pool
                .OrderBy(CountryRank)
                .ThenByDescending(ExactSeasons)
                .ToArray();
        }

        private static int ScoreTitle(string normalizedName, string? title)
        {
            var normalizedTitle = NormalizeTitle(title);

            if (string.Equals(normalizedName, normalizedTitle, StringComparison.Ordinal))
            {
                return TitleExactScore;
            }

            // Whole words only, otherwise "Wall" half matches "Wall Street".
            return normalizedTitle.Length > normalizedName.Length
                && normalizedTitle[normalizedName.Length] == ' '
                && normalizedTitle.StartsWith(normalizedName, StringComparison.Ordinal)
                    ? TitlePrefixScore
                    : 0;
        }

        private static int ScoreYear(int year, int? resultYear)
        {
            if (year <= 0 || resultYear is not int candidateYear)
            {
                return 0;
            }

            // Regional and festival release dates routinely straddle a new year, so a year off by one is as good as an exact one.
            return Math.Abs(candidateYear - year) <= 1 ? YearScore : 0;
        }

        /// <summary>
        /// Maps the TMDb provided roles for crew members to Jellyfin roles.
        /// </summary>
        /// <param name="crew">Crew member to map against the Jellyfin person types.</param>
        /// <returns>The Jellyfin person type.</returns>
        public static PersonKind MapCrewToPersonType(Crew crew)
        {
            if (string.Equals(crew.Department, "directing", StringComparison.OrdinalIgnoreCase)
                && string.Equals(crew.Job, "director", StringComparison.OrdinalIgnoreCase))
            {
                return PersonKind.Director;
            }

            if (string.Equals(crew.Department, "production", StringComparison.OrdinalIgnoreCase)
                && string.Equals(crew.Job, "producer", StringComparison.OrdinalIgnoreCase))
            {
                return PersonKind.Producer;
            }

            if (string.Equals(crew.Department, "writing", StringComparison.OrdinalIgnoreCase)
                && crew.Job is not null && _writerJobs.Contains(crew.Job))
            {
                return PersonKind.Writer;
            }

            return PersonKind.Unknown;
        }

        /// <summary>
        /// Maps an aggregated TMDb cast list, whose entries hold every role their member played.
        /// </summary>
        /// <param name="cast">The aggregated cast list, or <c>null</c>.</param>
        /// <param name="config">The configuration deciding how much of the cast to keep.</param>
        /// <param name="getProfileUrl">Resolves a profile path into an absolute image url.</param>
        /// <returns>One credit per role played.</returns>
        internal static IEnumerable<PersonInfo> MapAggregateCast(
            IReadOnlyList<CastAggregate>? cast,
            PluginConfiguration config,
            Func<string?, string?> getProfileUrl)
        {
            if (cast is null)
            {
                yield break;
            }

            var billed = cast
                .Where(member => !string.IsNullOrWhiteSpace(member.Name))
                .Where(member => !config.HideMissingCastMembers || !string.IsNullOrEmpty(member.ProfilePath))
                .OrderBy(member => member.Order)
                .Take(config.MaxCastMembers);

            foreach (var member in billed)
            {
                // An actor playing several characters over the run gets one aggregated entry holding
                // every role, so each of them becomes a credit of its own here. Their own billing puts
                // the character they played the longest first.
                var characters = member.Roles?
                    .Where(role => !string.IsNullOrWhiteSpace(role.Character))
                    .OrderByDescending(role => role.EpisodeCount)
                    .Select(role => role.Character!.Trim())
                    .ToArray();

                if (characters is null || characters.Length == 0)
                {
                    characters = [string.Empty];
                }

                foreach (var character in characters)
                {
                    yield return CreateCredit(member.Name!, member.Id, member.ProfilePath, member.Order, character, getProfileUrl);
                }
            }
        }

        /// <summary>
        /// Maps a TMDb cast list whose entries hold the one character their member is credited for.
        /// </summary>
        /// <param name="cast">The cast list, or <c>null</c>.</param>
        /// <param name="config">The configuration deciding how much of the cast to keep.</param>
        /// <param name="getProfileUrl">Resolves a profile path into an absolute image url.</param>
        /// <returns>One credit per cast entry.</returns>
        internal static IEnumerable<PersonInfo> MapCast(
            IReadOnlyList<Cast>? cast,
            PluginConfiguration config,
            Func<string?, string?> getProfileUrl)
        {
            if (cast is null)
            {
                yield break;
            }

            var billed = cast
                .Where(member => !string.IsNullOrWhiteSpace(member.Name))
                .Where(member => !config.HideMissingCastMembers || !string.IsNullOrEmpty(member.ProfilePath))
                .OrderBy(member => member.Order)
                .Take(config.MaxCastMembers);

            foreach (var member in billed)
            {
                yield return CreateCredit(member.Name!, member.Id, member.ProfilePath, member.Order, member.Character?.Trim() ?? string.Empty, getProfileUrl);
            }
        }

        private static PersonInfo CreateCredit(string name, int id, string? profilePath, int? order, string role, Func<string?, string?> getProfileUrl)
        {
            var personInfo = new PersonInfo
            {
                Name = name.Trim(),
                Role = role,
                Type = PersonKind.Actor,
                SortOrder = order,
                ImageUrl = getProfileUrl(profilePath)
            };

            if (id > 0)
            {
                personInfo.SetProviderId(MetadataProvider.Tmdb, id.ToString(CultureInfo.InvariantCulture));
            }

            return personInfo;
        }

        /// <summary>
        /// Determines whether a video is a trailer.
        /// </summary>
        /// <param name="video">The TMDb video.</param>
        /// <returns>A boolean indicating whether the video is a trailer.</returns>
        public static bool IsTrailerType(Video video)
        {
            return string.Equals(video.Site, "youtube", StringComparison.OrdinalIgnoreCase)
                   && (string.Equals(video.Type, "trailer", StringComparison.OrdinalIgnoreCase)
                       || string.Equals(video.Type, "teaser", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Normalizes a language string for use with TMDb's include image language parameter.
        /// </summary>
        /// <param name="preferredLanguage">The preferred language as either a 2 letter code with or without country code.</param>
        /// <param name="countryCode">The country code, ISO 3166-1.</param>
        /// <returns>The comma separated language string.</returns>
        public static string GetImageLanguagesParam(string preferredLanguage, string? countryCode = null)
        {
            var languages = new List<string>();

            if (!string.IsNullOrEmpty(preferredLanguage))
            {
                preferredLanguage = NormalizeLanguage(preferredLanguage, countryCode);

                // TMDb matches no images for es-419, only for the bare language or a country variant
                if (preferredLanguage.EndsWith("-419", StringComparison.Ordinal))
                {
                    preferredLanguage = preferredLanguage[..^4];
                }

                languages.Add(preferredLanguage);
            }

            languages.Add("null");

            // Always add English as fallback language
            if (!string.Equals(preferredLanguage, "en", StringComparison.OrdinalIgnoreCase))
            {
                languages.Add("en");
            }

            return string.Join(',', languages);
        }

        /// <summary>
        /// Normalizes a language string for use with TMDb's language parameter.
        /// </summary>
        /// <param name="language">The language code.</param>
        /// <param name="countryCode">The country code.</param>
        /// <returns>The normalized language code.</returns>
        [return: NotNullIfNotNull(nameof(language))]
        public static string? NormalizeLanguage(string? language, string? countryCode = null)
        {
            if (string.IsNullOrEmpty(language))
            {
                return language;
            }

            // Handle es-419 (Latin American Spanish) by converting to regional variant
            if (string.Equals(language, "es-419", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(countryCode))
            {
                language = string.Equals(countryCode, "AR", StringComparison.OrdinalIgnoreCase)
                    ? "es-AR"
                    : "es-MX";
            }

            // TMDb requires this to be uppercase
            // Everything after the hyphen must be written in uppercase due to a way TMDb wrote their API.
            // See here: https://www.themoviedb.org/talk/5119221d760ee36c642af4ad?page=3#56e372a0c3a3685a9e0019ab
            var parts = language.Split('-');

            if (parts.Length == 2)
            {
                // TMDb doesn't support Switzerland (de-CH, it-CH or fr-CH) so use the language (de, it or fr) without country code
                if (string.Equals(parts[1], "CH", StringComparison.OrdinalIgnoreCase))
                {
                    return parts[0];
                }

                language = parts[0] + "-" + parts[1].ToUpperInvariant();
            }

            return language;
        }

        /// <summary>
        /// Determines the language code to report for an image.
        /// </summary>
        /// <remarks>
        /// TMDb keeps an image's region in iso_3166_1, which is what separates a pt-PT poster from a pt-BR
        /// one. The region is added to the returned code only when it differs from the requested one, as in
        /// a pt-PT image for a pt-BR request. TMDb files nearly every image under a region, so adding it
        /// unconditionally would return en-US for an image that has to keep matching a plain "en" request.
        /// </remarks>
        /// <param name="imageLanguage">The image's ISO 639-1 language code.</param>
        /// <param name="imageRegion">The image's ISO 3166-1 country code.</param>
        /// <param name="requestLanguage">The requested language code.</param>
        /// <returns>The language code.</returns>
        public static string GetImageLanguage(string? imageLanguage, string? imageRegion, string? requestLanguage)
        {
            // TMDb now returns xx for no language instead of an empty string.
            if (string.IsNullOrEmpty(imageLanguage) || string.Equals(imageLanguage, "xx", StringComparison.OrdinalIgnoreCase))
            {
                return string.Empty;
            }

            if (string.IsNullOrEmpty(requestLanguage))
            {
                return imageLanguage;
            }

            var requestParts = requestLanguage.Split('-');

            if (requestParts.Length != 2 || !string.Equals(requestParts[0], imageLanguage, StringComparison.OrdinalIgnoreCase))
            {
                return imageLanguage;
            }

            return string.IsNullOrEmpty(imageRegion) || IsRequestedRegion(imageRegion, requestParts[1])
                ? requestLanguage
                : imageLanguage + "-" + imageRegion.ToUpperInvariant();
        }

        private static bool IsRequestedRegion(string imageRegion, string requestRegion)
        {
            // TMDb has no Latin American (419) region, it files those images under the individual countries.
            if (string.Equals(requestRegion, "419", StringComparison.Ordinal))
            {
                return !string.Equals(imageRegion, "ES", StringComparison.OrdinalIgnoreCase);
            }

            // TMDb has no Swiss variants either, NormalizeLanguage requests the bare language instead.
            return string.Equals(requestRegion, "CH", StringComparison.OrdinalIgnoreCase)
                || string.Equals(imageRegion, requestRegion, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Determines whether the configured image size fetches the image at its original resolution.
        /// An unset size falls back to <see cref="OriginalImageSize"/>, see TmdbClientManager.GetUrl.
        /// </summary>
        /// <param name="size">The configured image size.</param>
        /// <returns><c>true</c> if the original image is fetched; otherwise, <c>false</c>.</returns>
        public static bool IsOriginalImageSize(string? size)
            => string.IsNullOrEmpty(size) || string.Equals(size, OriginalImageSize, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Combines the metadata country code and the parental rating from the API into the value we store in our database.
        /// </summary>
        /// <param name="countryCode">The ISO 3166-1 country code of the rating country.</param>
        /// <param name="ratingValue">The rating value returned by the TMDb API.</param>
        /// <returns>The combined parental rating of country code+rating value.</returns>
        public static string BuildParentalRating(string countryCode, string ratingValue)
        {
            // Exclude US because we store US values as TV-14 without the country code.
            var ratingPrefix = string.Equals(countryCode, "US", StringComparison.OrdinalIgnoreCase) ? string.Empty : countryCode + "-";
            var newRating = ratingPrefix + ratingValue;

            return newRating.Replace("DE-", "FSK-", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Maps the alternative titles TMDb returns for a movie or tv show.
        /// </summary>
        /// <param name="titles">The TMDb alternative titles.</param>
        /// <returns>The titles, or <c>null</c> when TMDb did not return the list at all.</returns>
        public static AlternateTitle[]? MapAlternateTitles(IEnumerable<AlternativeTitle>? titles)
        {
            return titles?
                .Where(t => !string.IsNullOrWhiteSpace(t.Title))
                .Select(t => new AlternateTitle
                {
                    Title = t.Title!.Trim(),
                    CountryCode = string.IsNullOrWhiteSpace(t.Iso_3166_1) ? null : t.Iso_3166_1.Trim(),
                    Type = string.IsNullOrWhiteSpace(t.Type) ? null : t.Type.Trim()
                })
                .DistinctBy(t => t.Title, StringComparer.Ordinal)
                .ToArray();
        }

        /// <summary>
        /// A TMDb movie whose title matches the local name, as weighed by <see cref="PickMovieTitleMatch"/>.
        /// </summary>
        /// <param name="Id">The TMDb id.</param>
        /// <param name="VoteCount">The number of TMDb votes.</param>
        /// <param name="RuntimeMinutes">The TMDb runtime in minutes, or <c>null</c> if it was not looked up.</param>
        internal readonly record struct MovieTitleCandidate(int Id, int VoteCount, int? RuntimeMinutes);

        /// <summary>
        /// The episodes the local files give for a season.
        /// </summary>
        /// <param name="Count">How many episodes there are.</param>
        /// <param name="HighestEpisode">The highest episode number.</param>
        internal readonly record struct LocalSeason(int Count, int HighestEpisode);

        /// <summary>
        /// A series that matched a name as well as others did, with what is known of its seasons.
        /// </summary>
        /// <param name="Result">The search result.</param>
        /// <param name="SeasonEpisodeCounts">How many episodes TMDb lists in each season, or <c>null</c> when it is not known.</param>
        internal sealed record SeriesTie(SearchTv Result, IReadOnlyDictionary<int, int>? SeasonEpisodeCounts);
    }
}
