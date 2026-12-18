using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Extensions;
using MediaBrowser.Common.Net;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Providers;
using TMDbLib.Objects.Find;
using TMDbLib.Objects.General;
using TMDbLib.Objects.Search;
using ReleaseDatesContainer = TMDbLib.Objects.Movies.ReleaseDatesContainer;
using ReleaseDateType = TMDbLib.Objects.Movies.ReleaseDateType;

namespace MediaBrowser.Providers.Plugins.Tmdb.Movies
{
    /// <summary>
    /// Movie provider powered by TMDb.
    /// </summary>
    public class TmdbMovieProvider : IRemoteMetadataProvider<Movie, MovieInfo>, IHasOrder
    {
        private const int MaxAlternativeTitleCandidates = 5;

        // Detail lookups made to read runtimes when several movies share a title.
        private const int MaxTitleTieCandidates = 5;

        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ILibraryManager _libraryManager;
        private readonly TmdbClientManager _tmdbClientManager;

        /// <summary>
        /// Initializes a new instance of the <see cref="TmdbMovieProvider"/> class.
        /// </summary>
        /// <param name="libraryManager">The <see cref="ILibraryManager"/>.</param>
        /// <param name="httpClientFactory">The <see cref="IHttpClientFactory"/>.</param>
        /// <param name="tmdbClientManager">The <see cref="TmdbClientManager"/>.</param>
        public TmdbMovieProvider(
            ILibraryManager libraryManager,
            TmdbClientManager tmdbClientManager,
            IHttpClientFactory httpClientFactory)
        {
            _libraryManager = libraryManager;
            _tmdbClientManager = tmdbClientManager;
            _httpClientFactory = httpClientFactory;
        }

        /// <inheritdoc />
        public int Order => 1;

        /// <inheritdoc />
        public string Name => TmdbUtils.ProviderName;

        /// <inheritdoc />
        public async Task<IEnumerable<RemoteSearchResult>> GetSearchResults(MovieInfo searchInfo, CancellationToken cancellationToken)
        {
            if (searchInfo.TryGetTmdbId(out var tmdbId))
            {
                var movie = await _tmdbClientManager
                    .GetMovieAsync(
                        tmdbId,
                        searchInfo.MetadataLanguage,
                        TmdbUtils.GetImageLanguagesParam(searchInfo.MetadataLanguage, searchInfo.MetadataCountryCode),
                        searchInfo.MetadataCountryCode,
                        cancellationToken)
                    .ConfigureAwait(false);

                if (movie is not null)
                {
                    var remoteResult = new RemoteSearchResult
                    {
                        Name = movie.Title ?? movie.OriginalTitle,
                        SearchProviderName = Name,
                        ImageUrl = _tmdbClientManager.GetPosterUrl(movie.PosterPath),
                        Overview = movie.Overview
                    };

                    if (movie.ReleaseDate is not null)
                    {
                        var releaseDate = movie.ReleaseDate.Value.ToUniversalTime();
                        remoteResult.PremiereDate = releaseDate;
                        remoteResult.ProductionYear = releaseDate.Year;
                    }

                    remoteResult.SetProviderId(MetadataProvider.Tmdb, movie.Id.ToString(CultureInfo.InvariantCulture));
                    remoteResult.TrySetProviderId(MetadataProvider.Imdb, movie.ImdbId);

                    return [remoteResult];
                }
            }

            IReadOnlyList<SearchMovie>? movieResults = null;
            if (searchInfo.TryGetProviderId(MetadataProvider.Imdb, out var id))
            {
                var result = await _tmdbClientManager.FindByExternalIdAsync(
                    id,
                    FindExternalSource.Imdb,
                    TmdbUtils.GetImageLanguagesParam(searchInfo.MetadataLanguage, searchInfo.MetadataCountryCode),
                    searchInfo.MetadataCountryCode,
                    cancellationToken).ConfigureAwait(false);
                movieResults = result?.MovieResults;
            }

            if (movieResults is null && searchInfo.TryGetProviderId(MetadataProvider.Tvdb, out id))
            {
                var result = await _tmdbClientManager.FindByExternalIdAsync(
                    id,
                    FindExternalSource.TvDb,
                    TmdbUtils.GetImageLanguagesParam(searchInfo.MetadataLanguage, searchInfo.MetadataCountryCode),
                    searchInfo.MetadataCountryCode,
                    cancellationToken).ConfigureAwait(false);
                movieResults = result?.MovieResults;
            }

            if (movieResults is null)
            {
                movieResults = await _tmdbClientManager
                    .SearchMovieAsync(searchInfo.Name, searchInfo.Year ?? 0, searchInfo.MetadataLanguage, searchInfo.MetadataCountryCode, cancellationToken)
                    .ConfigureAwait(false);
            }

            if (movieResults is null)
            {
                return [];
            }

            var len = movieResults.Count;
            var remoteSearchResults = new RemoteSearchResult[len];
            for (var i = 0; i < len; i++)
            {
                remoteSearchResults[i] = MapSearchMovieToRemoteSearchResult(movieResults[i]);
            }

            return remoteSearchResults;
        }

        private RemoteSearchResult MapSearchMovieToRemoteSearchResult(SearchMovie movieResult)
        {
            var remoteSearchResult = new RemoteSearchResult
            {
                Name = movieResult.Title ?? movieResult.OriginalTitle,
                ImageUrl = _tmdbClientManager.GetPosterUrl(movieResult.PosterPath),
                Overview = movieResult.Overview,
                SearchProviderName = Name,
                OriginalLanguage = movieResult.OriginalLanguage
            };

            var releaseDate = movieResult.ReleaseDate?.ToUniversalTime();
            remoteSearchResult.PremiereDate = releaseDate;
            remoteSearchResult.ProductionYear = releaseDate?.Year;

            remoteSearchResult.SetProviderId(MetadataProvider.Tmdb, movieResult.Id.ToString(CultureInfo.InvariantCulture));
            return remoteSearchResult;
        }

        /// <inheritdoc />
        public async Task<MetadataResult<Movie>> GetMetadata(MovieInfo info, CancellationToken cancellationToken)
        {
            // A stored id that is not a TMDb id is treated as no id, so the search below can repair it
            // rather than the lookup failing for as long as the bad id stays on the item.
            info.TryGetTmdbId(out var tmdbId);
            var imdbId = info.GetProviderId(MetadataProvider.Imdb);
            var config = Plugin.Instance.Configuration;

            MatchAmbiguity? ambiguity = null;
            if (tmdbId <= 0 && string.IsNullOrEmpty(imdbId))
            {
                (tmdbId, ambiguity) = await FindMovieIdByTitleAsync(info, cancellationToken).ConfigureAwait(false);
            }

            if (tmdbId <= 0 && !string.IsNullOrEmpty(imdbId))
            {
                var movieResultFromImdbId = await _tmdbClientManager.FindByExternalIdAsync(imdbId, FindExternalSource.Imdb, info.MetadataLanguage, info.MetadataCountryCode, cancellationToken).ConfigureAwait(false);
                if (movieResultFromImdbId?.MovieResults?.Count > 0)
                {
                    tmdbId = movieResultFromImdbId.MovieResults[0].Id;
                }
            }

            if (tmdbId <= 0)
            {
                return new MetadataResult<Movie> { MatchAmbiguity = ambiguity };
            }

            var movieResult = await _tmdbClientManager
                .GetMovieAsync(tmdbId, info.MetadataLanguage, TmdbUtils.GetImageLanguagesParam(info.MetadataLanguage, info.MetadataCountryCode), info.MetadataCountryCode, cancellationToken)
                .ConfigureAwait(false);

            if (movieResult is null)
            {
                return new MetadataResult<Movie>();
            }

            var movie = new Movie
            {
                Name = movieResult.Title ?? movieResult.OriginalTitle,
                OriginalTitle = movieResult.OriginalTitle,
                AlternateTitles = TmdbUtils.MapAlternateTitles(movieResult.AlternativeTitles?.Titles),
                Overview = movieResult.Overview?.Replace("\n\n", "\n", StringComparison.InvariantCulture),
                Tagline = movieResult.Tagline,
                ProductionLocations = movieResult.ProductionCountries?.Select(pc => pc.Name).ToArray() ?? Array.Empty<string>()
            };
            var metadataResult = new MetadataResult<Movie>
            {
                HasMetadata = true,
                ResultLanguage = info.MetadataLanguage,
                Item = movie
            };

            movie.SetProviderId(MetadataProvider.Tmdb, tmdbId.ToString(CultureInfo.InvariantCulture));
            movie.TrySetProviderId(MetadataProvider.Imdb, movieResult.ImdbId);
            if (movieResult.BelongsToCollection is not null)
            {
                movie.SetProviderId(MetadataProvider.TmdbCollection, movieResult.BelongsToCollection.Id.ToString(CultureInfo.InvariantCulture));
                movie.CollectionName = movieResult.BelongsToCollection.Name;
            }

            movie.CommunityRating = Convert.ToSingle(movieResult.VoteAverage);

            if (movieResult.ReleaseDates?.Results is not null)
            {
                var ourCertification = GetCertification(movieResult.ReleaseDates.Results, info.MetadataCountryCode);

                if (ourCertification is not null)
                {
                    movie.OfficialRating = TmdbUtils.BuildParentalRating(info.MetadataCountryCode, ourCertification);
                }
                else
                {
                    var usCertification = GetCertification(movieResult.ReleaseDates.Results, "US");
                    if (usCertification is not null)
                    {
                        movie.OfficialRating = usCertification;
                    }
                }
            }

            movie.PremiereDate = movieResult.ReleaseDate;
            movie.ProductionYear = movieResult.ReleaseDate?.Year;

            if (movieResult.ProductionCompanies is not null)
            {
                movie.SetStudios(movieResult.ProductionCompanies.Select(c => c.Name));
            }

            var genres = movieResult.Genres;

            if (genres is not null)
            {
                foreach (var genre in genres.Select(g => g.Name).Trimmed())
                {
                    movie.AddGenre(genre);
                }
            }

            if (movieResult.Keywords?.Keywords is not null)
            {
                foreach (var keyword in movieResult.Keywords.Keywords)
                {
                    var name = keyword.Name;
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        movie.AddTag(name);
                    }
                }
            }

            if (movieResult.Credits?.Cast is not null)
            {
                var castQuery = movieResult.Credits.Cast.AsEnumerable();

                if (config.HideMissingCastMembers)
                {
                    castQuery = castQuery.Where(a => !string.IsNullOrEmpty(a.ProfilePath));
                }

                castQuery = castQuery.OrderBy(a => a.Order).Take(config.MaxCastMembers);

                foreach (var actor in castQuery)
                {
                    if (string.IsNullOrWhiteSpace(actor.Name))
                    {
                        continue;
                    }

                    var personInfo = new PersonInfo
                    {
                        Name = actor.Name.Trim(),
                        Role = actor.Character?.Trim() ?? string.Empty,
                        Type = PersonKind.Actor,
                        SortOrder = actor.Order
                    };

                    if (!string.IsNullOrWhiteSpace(actor.ProfilePath))
                    {
                        personInfo.ImageUrl = _tmdbClientManager.GetProfileUrl(actor.ProfilePath);
                    }

                    if (actor.Id > 0)
                    {
                        personInfo.SetProviderId(MetadataProvider.Tmdb, actor.Id.ToString(CultureInfo.InvariantCulture));
                    }

                    metadataResult.AddPerson(personInfo);
                }
            }

            if (movieResult.Credits?.Crew is not null)
            {
                var crewQuery = movieResult.Credits.Crew
                    .Select(crewMember => new
                    {
                        CrewMember = crewMember,
                        PersonType = TmdbUtils.MapCrewToPersonType(crewMember)
                    })
                    .Where(entry => TmdbUtils.WantedCrewKinds.Contains(entry.PersonType));

                if (config.HideMissingCrewMembers)
                {
                    crewQuery = crewQuery.Where(entry => !string.IsNullOrEmpty(entry.CrewMember.ProfilePath));
                }

                crewQuery = crewQuery.Take(config.MaxCrewMembers);

                foreach (var entry in crewQuery)
                {
                    var crewMember = entry.CrewMember;

                    if (string.IsNullOrWhiteSpace(crewMember.Name))
                    {
                        continue;
                    }

                    var personInfo = new PersonInfo
                    {
                        Name = crewMember.Name.Trim(),
                        Role = crewMember.Job?.Trim() ?? string.Empty,
                        Type = entry.PersonType
                    };

                    if (!string.IsNullOrWhiteSpace(crewMember.ProfilePath))
                    {
                        personInfo.ImageUrl = _tmdbClientManager.GetProfileUrl(crewMember.ProfilePath);
                    }

                    if (crewMember.Id > 0)
                    {
                        personInfo.SetProviderId(MetadataProvider.Tmdb, crewMember.Id.ToString(CultureInfo.InvariantCulture));
                    }

                    metadataResult.AddPerson(personInfo);
                }
            }

            if (movieResult.Videos?.Results is not null)
            {
                var trailers = new List<MediaUrl>();

                var sortedVideos = movieResult.Videos.Results
                    .OrderByDescending(video => string.Equals(video.Type, "trailer", StringComparison.OrdinalIgnoreCase));

                foreach (var video in sortedVideos)
                {
                    if (!TmdbUtils.IsTrailerType(video))
                    {
                        continue;
                    }

                    trailers.Add(new MediaUrl
                    {
                        Url = string.Format(CultureInfo.InvariantCulture, "https://www.youtube.com/watch?v={0}", video.Key),
                        Name = video.Name
                    });
                }

                movie.RemoteTrailers = trailers;
            }

            if (!string.IsNullOrEmpty(movieResult.OriginalLanguage))
            {
                movie.OriginalLanguage = movieResult.OriginalLanguage;
            }

            return metadataResult;
        }

        private async Task<(int Id, MatchAmbiguity? Ambiguity)> FindMovieIdByTitleAsync(MovieInfo info, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(info.Name))
            {
                return (0, null);
            }

            var parsedName = _libraryManager.ParseName(info.Name);
            // The stored production year can come from the container creation date. A year in the
            // parsed name is stronger evidence and can distinguish movies that share the same title.
            var year = parsedName.Year.GetValueOrDefault();
            var searchName = TmdbUtils.CleanName(parsedName.Name);
            var fallbackName = TmdbUtils.GetMovieFallbackSearchName(parsedName.Name);
            SearchMovie[] candidates = [];
            var normalizedName = string.Empty;

            foreach (var name in new[] { searchName, fallbackName }.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (name.Length == 0)
                {
                    continue;
                }

                normalizedName = TmdbUtils.NormalizeTitle(name.RemoveDiacritics());
                var results = await _tmdbClientManager.SearchMovieAsync(name, year, info.MetadataLanguage, info.MetadataCountryCode, cancellationToken).ConfigureAwait(false);
                candidates = (results ?? [])
                    .Where(movie => year == 0 || (movie.ReleaseDate is DateTime releaseDate && Math.Abs(releaseDate.Year - year) <= 1))
                    .Concat(candidates)
                    .DistinctBy(movie => movie.Id)
                    .ToArray();

                var titleMatches = candidates
                    .Where(movie => TmdbUtils.MatchesMovieTitle(normalizedName, movie.Title) || TmdbUtils.MatchesMovieTitle(normalizedName, movie.OriginalTitle))
                    .ToArray();
                if (titleMatches.Length > 0)
                {
                    if (titleMatches.Length == 1)
                    {
                        return (titleMatches[0].Id, null);
                    }

                    var picked = await PickAmongTitleMatchesAsync(titleMatches, info, cancellationToken).ConfigureAwait(false);
                    return (picked, picked > 0 ? null : CreateUndecided(titleMatches));
                }
            }

            // TMDb searches alternate titles but only returns the main and original titles in search results.
            var alternativeMatches = new List<SearchMovie>();
            foreach (var movie in candidates.Take(MaxAlternativeTitleCandidates))
            {
                var titles = await _tmdbClientManager.GetMovieAlternativeTitlesAsync(movie.Id, cancellationToken).ConfigureAwait(false);
                if (titles.Any(title => TmdbUtils.MatchesMovieAlternativeTitle(normalizedName, title.Title)))
                {
                    alternativeMatches.Add(movie);
                }
            }

            return alternativeMatches.Count switch
            {
                0 => (0, null),
                1 => (alternativeMatches[0].Id, null),
                _ => (0, CreateUndecided(alternativeMatches))
            };
        }

        private MatchAmbiguity CreateUndecided(IEnumerable<SearchMovie> movies)
            => new(MatchSuggestionReason.Undecided, movies.Select(MapSearchMovieToRemoteSearchResult).ToArray());

        // Several movies can share a title exactly (a well-known film and obscure shorts, or a remake),
        // and without a year in the name the search cannot tell them apart. Weigh the file's runtime
        // and TMDb's vote counts instead, and still return no match when neither settles it.
        private async Task<int> PickAmongTitleMatchesAsync(IReadOnlyList<SearchMovie> titleMatches, MovieInfo info, CancellationToken cancellationToken)
        {
            TimeSpan? fileRuntime = info.RunTimeTicks > 0 ? TimeSpan.FromTicks(info.RunTimeTicks.Value) : null;
            var imageLanguages = TmdbUtils.GetImageLanguagesParam(info.MetadataLanguage, info.MetadataCountryCode);
            var candidates = new List<TmdbUtils.MovieTitleCandidate>(titleMatches.Count);

            foreach (var (match, index) in titleMatches.Select((match, index) => (match, index)))
            {
                int? runtime = null;
                if (fileRuntime.HasValue && index < MaxTitleTieCandidates)
                {
                    // Search results carry no runtime. Fetch the details the same way GetMetadata does,
                    // so the chosen movie is served from the cache afterwards.
                    var details = await _tmdbClientManager
                        .GetMovieAsync(match.Id, info.MetadataLanguage, imageLanguages, info.MetadataCountryCode, cancellationToken)
                        .ConfigureAwait(false);
                    runtime = details?.Runtime;
                }

                candidates.Add(new TmdbUtils.MovieTitleCandidate(match.Id, match.VoteCount, runtime));
            }

            return TmdbUtils.PickMovieTitleMatch(candidates, fileRuntime);
        }

        private static string? GetCertification(IEnumerable<ReleaseDatesContainer> releases, string? countryCode)
        {
            var certified = releases
                .FirstOrDefault(r => string.Equals(r.Iso_3166_1, countryCode, StringComparison.OrdinalIgnoreCase))?
                .ReleaseDates?
                .Where(r => !string.IsNullOrWhiteSpace(r.Certification))
                .ToArray();

            // A country lists one entry per release type; the theatrical one carries the rating that applies.
            return (certified?.FirstOrDefault(r => r.Type == ReleaseDateType.Theatrical) ?? certified?.FirstOrDefault())?.Certification;
        }

        /// <inheritdoc />
        public Task<HttpResponseMessage> GetImageResponse(string url, CancellationToken cancellationToken)
        {
            return _httpClientFactory.CreateClient(NamedClient.Default).GetAsync(url, cancellationToken);
        }
    }
}
