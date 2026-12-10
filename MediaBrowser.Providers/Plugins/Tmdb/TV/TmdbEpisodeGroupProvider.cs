using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging;
using TMDbLib.Objects.TvShows;

namespace MediaBrowser.Providers.Plugins.Tmdb.TV
{
    /// <summary>
    /// Sets a series' TMDb episode group when its files are numbered by seasons TMDb does not list.
    /// </summary>
    /// <remarks>
    /// TMDb keeps some shows, anime especially, as one long season, while their files are numbered by the
    /// seasons they aired in. Episode lookups and missing episodes then find nothing at "season 3, episode 7".
    /// When the files do not fit TMDb's seasons but do fit one of the series' episode groups, that group is
    /// stored on the series, as if it had been entered under its external ids. Episode metadata, images and
    /// missing episodes already follow the stored group. A series that already has a group, or whose display
    /// order was chosen by the user, is left alone.
    /// </remarks>
    public class TmdbEpisodeGroupProvider : ICustomMetadataProvider<Series>, IHasItemChangeMonitor, IHasOrder
    {
        // Each candidate group is one TMDb request (cached); shows rarely have more.
        private const int MaxCandidateGroups = 10;

        private readonly TmdbClientManager _tmdbClientManager;
        private readonly ILibraryManager _libraryManager;
        private readonly ILogger<TmdbEpisodeGroupProvider> _logger;

        /// <summary>
        /// Initializes a new instance of the <see cref="TmdbEpisodeGroupProvider"/> class.
        /// </summary>
        /// <param name="tmdbClientManager">The <see cref="TmdbClientManager"/>.</param>
        /// <param name="libraryManager">The <see cref="ILibraryManager"/>.</param>
        /// <param name="logger">The <see cref="ILogger{TmdbEpisodeGroupProvider}"/>.</param>
        public TmdbEpisodeGroupProvider(TmdbClientManager tmdbClientManager, ILibraryManager libraryManager, ILogger<TmdbEpisodeGroupProvider> logger)
        {
            _tmdbClientManager = tmdbClientManager;
            _libraryManager = libraryManager;
            _logger = logger;
        }

        /// <inheritdoc />
        public string Name => TmdbUtils.ProviderName;

        /// <inheritdoc />
        // After the remote series provider has set the TMDb id, and before the missing episode provider (100)
        // builds placeholders from the series' episode order.
        public int Order => 50;

        /// <inheritdoc />
        public bool HasChanged(BaseItem item, IDirectoryService directoryService)
        {
            // Episode files TMDb never identified are the sign that the files and TMDb number seasons differently.
            // Series whose episodes all matched cost nothing on an incremental scan.
            return item is Series series
                && IsCandidate(series)
                && series.GetRecursiveChildren(i => i is Episode episode && !episode.IsVirtualItem && !episode.HasProviderId(MetadataProvider.Tmdb)).Count > 0;
        }

        /// <inheritdoc />
        public async Task<ItemUpdateType> FetchAsync(Series item, MetadataRefreshOptions options, CancellationToken cancellationToken)
        {
            if (!IsCandidate(item)
                || !int.TryParse(item.GetProviderId(MetadataProvider.Tmdb), NumberStyles.Integer, CultureInfo.InvariantCulture, out var seriesTmdbId)
                || seriesTmdbId <= 0)
            {
                return ItemUpdateType.None;
            }

            var localEpisodes = GetLocalEpisodes(item);
            if (localEpisodes.Count == 0)
            {
                return ItemUpdateType.None;
            }

            var language = item.GetPreferredMetadataLanguage();
            var countryCode = item.GetPreferredMetadataCountryCode();
            var tmdbSeries = await _tmdbClientManager
                .GetSeriesAsync(seriesTmdbId, language, TmdbUtils.GetImageLanguagesParam(language, countryCode), countryCode, cancellationToken)
                .ConfigureAwait(false);

            if (tmdbSeries?.Seasons is null)
            {
                return ItemUpdateType.None;
            }

            var airedLayout = tmdbSeries.Seasons
                .GroupBy(s => s.SeasonNumber)
                .ToDictionary(g => g.Key, g => g.First().EpisodeCount);
            if (TmdbEpisodeGroupSelector.Fits(localEpisodes, airedLayout))
            {
                return ItemUpdateType.None;
            }

            var candidates = new List<(string Id, TvGroupType Type, IReadOnlyDictionary<int, int> Layout)>();
            var names = new Dictionary<string, string?>();
            foreach (var groupInfo in (tmdbSeries.EpisodeGroups?.Results ?? []).Where(g => g.GroupCount > 0 && !string.IsNullOrEmpty(g.Id)).Take(MaxCandidateGroups))
            {
                cancellationToken.ThrowIfCancellationRequested();

                var groupId = groupInfo.Id!;
                var group = await _tmdbClientManager.GetEpisodeGroupAsync(groupId, language, countryCode, cancellationToken).ConfigureAwait(false);
                if (group?.Groups is null)
                {
                    continue;
                }

                IReadOnlyDictionary<int, int> layout = TmdbMissingEpisodeProvider.BuildGroupListings(group)
                    .ToDictionary(l => l.SeasonNumber, l => l.Episodes.Count);
                candidates.Add((groupId, groupInfo.Type, layout));
                names[groupId] = groupInfo.Name;
            }

            var chosen = TmdbEpisodeGroupSelector.ChooseGroup(localEpisodes, candidates);
            if (chosen is null)
            {
                _logger.LogInformation(
                    "The episodes of {SeriesName} do not fit TMDb's seasons, and no single TMDb episode group fits them (checked {Count}); set one under its external ids",
                    item.Name,
                    candidates.Count);
                return ItemUpdateType.None;
            }

            _logger.LogInformation(
                "Using TMDb episode group {EpisodeGroupName} ({EpisodeGroupId}) for {SeriesName}: its episodes do not fit TMDb's seasons",
                names[chosen],
                chosen,
                item.Name);
            item.SetProviderId(TmdbEpisodeGroupId.ProviderKey, chosen);
            return ItemUpdateType.MetadataEdit;
        }

        // A stored group, or a display order the user picked (which already selects a group by type),
        // is a choice this provider must not override.
        private static bool IsCandidate(Series series)
            => Plugin.Instance?.Configuration is not null
                && series.HasProviderId(MetadataProvider.Tmdb)
                && !series.HasProviderId(TmdbEpisodeGroupId.ProviderKey)
                && string.IsNullOrEmpty(series.DisplayOrder);

        private List<(int Season, int Episode)> GetLocalEpisodes(Series series)
        {
            var keys = new List<(int Season, int Episode)>();
            foreach (var episode in series.GetRecursiveChildren(i => i is Episode).OfType<Episode>())
            {
                if (episode.IsVirtualItem)
                {
                    continue;
                }

                // Episodes added in this scan are refreshed after the series, so their numbers may not be set yet.
                if (!episode.IndexNumber.HasValue || !episode.ParentIndexNumber.HasValue)
                {
                    try
                    {
                        _libraryManager.FillMissingEpisodeNumbersFromPath(episode, false);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error resolving episode number from path for {Path}", episode.Path);
                    }
                }

                if (episode.ParentIndexNumber is not > 0 || episode.IndexNumber is not int first)
                {
                    continue;
                }

                var last = Math.Max(first, episode.IndexNumberEnd ?? first);
                for (var number = first; number <= last; number++)
                {
                    keys.Add((episode.ParentIndexNumber.Value, number));
                }
            }

            return keys;
        }
    }
}
