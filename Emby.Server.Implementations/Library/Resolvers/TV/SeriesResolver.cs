#nullable disable

#pragma warning disable CS1591

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Emby.Naming.Common;
using Emby.Naming.TV;
using Emby.Naming.Video;
using Jellyfin.Data.Enums;
using Jellyfin.Extensions;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Controller.Resolvers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.IO;
using MediaBrowser.Model.Providers;
using Microsoft.Extensions.Logging;
using SeriesLookupInfo = MediaBrowser.Controller.Providers.SeriesInfo;

namespace Emby.Server.Implementations.Library.Resolvers.TV
{
    /// <summary>
    /// Class SeriesResolver.
    /// </summary>
    public class SeriesResolver : GenericFolderResolver<Series>
    {
        private static readonly HashSet<string> EmptySeriesFolderFileExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".png", ".webp", ".tbn"
        };

        private readonly ILogger<SeriesResolver> _logger;
        private readonly NamingOptions _namingOptions;

        /// <summary>
        /// Initializes a new instance of the <see cref="SeriesResolver"/> class.
        /// </summary>
        /// <param name="logger">The logger.</param>
        /// <param name="namingOptions">The naming options.</param>
        public SeriesResolver(ILogger<SeriesResolver> logger, NamingOptions namingOptions)
        {
            _logger = logger;
            _namingOptions = namingOptions;
        }

        /// <summary>
        /// Gets the priority.
        /// </summary>
        /// <value>The priority.</value>
        public override ResolverPriority Priority => ResolverPriority.Second;

        /// <summary>
        /// Resolves the specified args.
        /// </summary>
        /// <param name="args">The args.</param>
        /// <returns>Series.</returns>
        protected override Series Resolve(ItemResolveArgs args)
        {
            if (args.IsDirectory)
            {
                if (args.HasParent<Series>() || args.HasParent<Season>())
                {
                    return null;
                }

                if (args.Parent is not null && args.Parent.IsRoot)
                {
                    return null;
                }

                var seriesInfo = Naming.TV.SeriesResolver.Resolve(_namingOptions, args.Path);

                var collectionType = args.GetCollectionType();
                if (collectionType == CollectionType.tvshows)
                {
                    // TODO refactor into separate class or something, this is copied from LibraryManager.GetConfiguredContentType
                    var configuredContentType = args.GetConfiguredContentType();
                    if (configuredContentType != CollectionType.tvshows)
                    {
                        return new Series
                        {
                            Path = args.Path,
                            Name = seriesInfo.Name,
                            ProductionYear = seriesInfo.Year
                        };
                    }
                }
                else if (collectionType is null)
                {
                    if (args.ContainsFileSystemEntryByName("tvshow.nfo"))
                    {
                        if (args.Parent is not null && args.Parent.IsRoot)
                        {
                            // For now, return null, but if we want to allow this in the future then add some additional checks to guard against a misplaced tvshow.nfo
                            return null;
                        }

                        return new Series
                        {
                            Path = args.Path,
                            Name = seriesInfo.Name
                        };
                    }

                    if (args.Parent is not null && args.Parent.IsRoot)
                    {
                        return null;
                    }

                    if (IsSeriesFolder(args.Path, args.FileSystemChildren, false)
                        || IsEmptySeriesFolder(args.Path, args.GetActualFileSystemChildren()))
                    {
                        return new Series
                        {
                            Path = args.Path,
                            Name = seriesInfo.Name,
                            ProductionYear = seriesInfo.Year
                        };
                    }
                }
            }

            return null;
        }

        /// <summary>
        /// Checks whether a folder in a library of mixed content is a series that has no episodes yet, such as one
        /// that has not aired. It is named like a series and holds nothing but artwork, so that the
        /// metadata providers can identify it by its name.
        /// </summary>
        /// <param name="path">The folder.</param>
        /// <param name="children">What the folder holds.</param>
        /// <returns><c>true</c> when the folder holds no media, and no folders.</returns>
        private static bool IsEmptySeriesFolder(string path, IEnumerable<FileSystemMetadata> children)
        {
            var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            // Recycle bins, indexes and the like are not shows
            if (string.IsNullOrWhiteSpace(name) || name[0] is '.' or '@' or '$' or '#')
            {
                return false;
            }

            foreach (var child in children)
            {
                if (child.IsDirectory || !EmptySeriesFolderFileExtensions.Contains(Path.GetExtension(child.FullName)))
                {
                    return false;
                }
            }

            return true;
        }

        private bool IsSeriesFolder(
            string path,
            IEnumerable<FileSystemMetadata> fileSystemChildren,
            bool isTvContentType)
        {
            var episodeResolver = new Naming.TV.EpisodeResolver(_namingOptions);
            foreach (var child in fileSystemChildren)
            {
                if (child.IsDirectory)
                {
                    if (IsSeasonFolder(child.FullName, path, isTvContentType))
                    {
                        _logger.LogDebug("{Path} is a series because of season folder {Dir}.", path, child.FullName);
                        return true;
                    }
                }
                else if (VideoResolver.IsVideoFile(child.FullName, _namingOptions))
                {
                    // A bare episode number is also common in movie packs. Require a season
                    // number here and leave ambiguous folders for the scan's metadata check.
                    // Keep the separator required by some naming rules and exclude ancestor directories.
                    var filename = Path.DirectorySeparatorChar + Path.GetFileName(child.FullName);
                    var episodeInfo = episodeResolver.Resolve(filename, false, isOptimistic: false, fillExtendedInfo: false);
                    if (episodeInfo?.EpisodeNumber is not null && episodeInfo.SeasonNumber is not null)
                    {
                        return true;
                    }
                }
            }

            _logger.LogDebug("{Path} is not a series folder.", path);
            return false;
        }

        /// <summary>
        /// Checks whether a folder of video files with no season folders holds the episodes of one series.
        /// </summary>
        /// <remarks>
        /// Every video must be numbered as an episode, with no number used twice, and at least two must be. Files
        /// named after the series, such as "Show - 05", must all give the same name. Files that only give the
        /// episode, such as "ep.05 - Title", leave the series' name to the folder.
        /// </remarks>
        /// <param name="path">The folder.</param>
        /// <param name="files">What the folder holds.</param>
        /// <returns>
        /// The series, whether the folder name gives a season that the files agree with, the series' name as the
        /// files give it (<c>null</c> when they do not), and the highest episode number when neither the files nor
        /// the folder give a season (<c>null</c> when they do). <c>null</c> when it is not a series.
        /// </returns>
        internal (Series Series, bool HasSeasonMarker, string EpisodeSeriesName, int? UnseasonedLastEpisode)? AnalyzeFlatFolder(string path, IEnumerable<FileSystemMetadata> files)
        {
            var (seriesInfo, folderSeason) = Naming.TV.SeriesResolver.ResolveFlatFolder(_namingOptions, path);
            var normalizedName = seriesInfo.Name.GetCleanValue();
            var episodeResolver = new Naming.TV.EpisodeResolver(_namingOptions);
            var episodeNumbers = new HashSet<(int? Season, int Episode)>();
            string episodeSeriesName = null;
            string normalizedEpisodeName = null;
            var hasEpisodeSeason = false;
            var lastEpisode = 0;

            foreach (var file in files)
            {
                if (file.IsDirectory || !VideoResolver.IsVideoFile(file.FullName, _namingOptions)
                    || ExtraRuleResolver.GetExtraInfo(file.FullName, _namingOptions, path).ExtraType is not null)
                {
                    continue;
                }

                var episode = episodeResolver.Resolve(file.FullName, false, isNamed: true, isOptimistic: false, allowFlatEpisodeNames: true);
                if (episode?.EpisodeNumber is not int number
                    || (episode.SeasonNumber is null && number is >= 1900 and <= 2099)
                    || !episodeNumbers.Add((episode.SeasonNumber ?? folderSeason, number)))
                {
                    return null;
                }

                hasEpisodeSeason |= episode.SeasonNumber.HasValue;
                lastEpisode = Math.Max(lastEpisode, Math.Max(number, episode.EndingEpisodeNumber ?? number));

                // Only the episode is in the name, so the folder names the series
                if (string.IsNullOrWhiteSpace(episode.SeriesName))
                {
                    continue;
                }

                var episodeName = episode.SeriesName.GetCleanValue();
                episodeSeriesName ??= episode.SeriesName;
                normalizedEpisodeName ??= episodeName;
                if (episodeName.Length == 0 || !string.Equals(normalizedEpisodeName, episodeName, StringComparison.Ordinal))
                {
                    return null;
                }
            }

            if (episodeNumbers.Count < 2 || normalizedName.Length == 0)
            {
                return null;
            }

            var series = new Series { Path = path, Name = seriesInfo.Name, ProductionYear = seriesInfo.Year };
            SetProviderIdFromPath(series, path);

            // A season in the folder's name is only trusted without a lookup when the files name the same series
            var hasSeasonMarker = folderSeason.HasValue && string.Equals(normalizedName, normalizedEpisodeName, StringComparison.Ordinal);
            int? unseasonedLastEpisode = folderSeason.HasValue || hasEpisodeSeason ? null : lastEpisode;
            return (series, hasSeasonMarker, episodeSeriesName, unseasonedLastEpisode);
        }

        internal async Task<RemoteSearchResult> FindSeriesMetadataAsync(
            SeriesLookupInfo lookup,
            IEnumerable<IMetadataProvider<Series>> providers,
            CancellationToken cancellationToken)
        {
            var normalizedName = lookup.Name.GetCleanValue();
            var normalizedEpisodeName = (lookup.EpisodeSeriesName ?? lookup.Name).GetCleanValue();
            foreach (var provider in providers.OfType<IRemoteSearchProvider<SeriesLookupInfo>>())
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var results = await provider.GetSearchResults(lookup, cancellationToken).ConfigureAwait(false);
                    var matches = results.Where(result => result.ProviderIds.Count > 0
                        && (lookup.ProviderIds.Any(id => string.Equals(result.GetProviderId(id.Key), id.Value, StringComparison.OrdinalIgnoreCase))
                            || ((!lookup.Year.HasValue || lookup.Year == result.ProductionYear)
                                && MatchesTitle(result, normalizedName)
                                && MatchesTitle(result, normalizedEpisodeName))));
                    RemoteSearchResult match = null;
                    foreach (var result in matches)
                    {
                        if (match is not null && !match.ProviderIds.Any(id => string.Equals(result.GetProviderId(id.Key), id.Value, StringComparison.OrdinalIgnoreCase)))
                        {
                            match = null;
                            break;
                        }

                        match ??= result;
                    }

                    if (match is not null)
                    {
                        return match;
                    }
                }
                catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
                {
                    _logger.LogDebug(ex, "Series lookup failed for {Path} with {Provider}", lookup.Path, provider.Name);
                }
            }

            return null;
        }

        private static bool MatchesTitle(RemoteSearchResult result, string title)
            => string.Equals(result.Name.GetCleanValue(), title, StringComparison.Ordinal)
                || result.AlternateSeriesTitles.Any(name => string.Equals(name.GetCleanValue(), title, StringComparison.Ordinal));

        /// <summary>
        /// Determines whether [is season folder] [the specified path].
        /// </summary>
        /// <param name="path">The path.</param>
        /// <param name="parentPath">The parentpath.</param>
        /// <param name="isTvContentType">if set to <c>true</c> [is tv content type].</param>
        /// <returns><c>true</c> if [is season folder] [the specified path]; otherwise, <c>false</c>.</returns>
        private static bool IsSeasonFolder(string path, string parentPath, bool isTvContentType)
        {
            var seasonNumber = SeasonPathParser.Parse(path, parentPath, isTvContentType, isTvContentType).SeasonNumber;

            return seasonNumber.HasValue;
        }

        /// <summary>
        /// Sets the initial item values.
        /// </summary>
        /// <param name="item">The item.</param>
        /// <param name="args">The args.</param>
        protected override void SetInitialItemValues(Series item, ItemResolveArgs args)
        {
            base.SetInitialItemValues(item, args);

            SetProviderIdFromPath(item, args.Path);
        }

        /// <summary>
        /// Sets the provider id from path.
        /// </summary>
        /// <param name="item">The item.</param>
        /// <param name="path">The path.</param>
        private static void SetProviderIdFromPath(Series item, string path)
        {
            var justName = Path.GetFileName(path.AsSpan());

            var imdbId = justName.GetAttributeValue("imdbid");
            item.TrySetProviderId(MetadataProvider.Imdb, imdbId);

            var tvdbId = justName.GetAttributeValue("tvdbid");
            item.TrySetProviderId(MetadataProvider.Tvdb, tvdbId);

            var tvmazeId = justName.GetAttributeValue("tvmazeid");
            item.TrySetProviderId(MetadataProvider.TvMaze, tvmazeId);

            var tmdbId = justName.GetAttributeValue("tmdbid");
            item.TrySetProviderId(MetadataProvider.Tmdb, tmdbId);

            var anidbId = justName.GetAttributeValue("anidbid");
            item.TrySetProviderId("AniDB", anidbId);

            var aniListId = justName.GetAttributeValue("anilistid");
            item.TrySetProviderId("AniList", aniListId);

            var aniSearchId = justName.GetAttributeValue("anisearchid");
            item.TrySetProviderId("AniSearch", aniSearchId);
        }
    }
}
