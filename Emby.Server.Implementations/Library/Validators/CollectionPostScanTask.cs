using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Enums;
using MediaBrowser.Controller.Collections;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.IO;
using MediaBrowser.Model.Net;
using Microsoft.Extensions.Logging;

namespace Emby.Server.Implementations.Library.Validators;

/// <summary>
/// Class CollectionPostScanTask.
/// </summary>
public class CollectionPostScanTask : ILibraryPostScanTask
{
    private static readonly ImageType[] _collectionImageTypes = [ImageType.Primary, ImageType.Backdrop, ImageType.Banner];

    private readonly ILibraryManager _libraryManager;
    private readonly ICollectionManager _collectionManager;
    private readonly IProviderManager _providerManager;
    private readonly ILogger<CollectionPostScanTask> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="CollectionPostScanTask" /> class.
    /// </summary>
    /// <param name="libraryManager">The library manager.</param>
    /// <param name="collectionManager">The collection manager.</param>
    /// <param name="providerManager">The provider manager.</param>
    /// <param name="logger">The logger.</param>
    public CollectionPostScanTask(
        ILibraryManager libraryManager,
        ICollectionManager collectionManager,
        IProviderManager providerManager,
        ILogger<CollectionPostScanTask> logger)
    {
        _libraryManager = libraryManager;
        _collectionManager = collectionManager;
        _providerManager = providerManager;
        _logger = logger;
    }

    /// <summary>
    /// Runs the specified progress.
    /// </summary>
    /// <param name="progress">The progress.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Task.</returns>
    public async Task Run(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var collectionNameMoviesMap = new Dictionary<string, HashSet<Guid>>();
        var folderMovies = new Dictionary<Guid, List<(string? Name, string? ProviderId)>>();

        foreach (var library in _libraryManager.RootFolder.Children)
        {
            if (!_libraryManager.GetLibraryOptions(library).AutomaticallyAddToCollection)
            {
                continue;
            }

            var startIndex = 0;
            var pagesize = 1000;

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var movies = _libraryManager.GetItemList(new InternalItemsQuery
                {
                    MediaTypes = [MediaType.Video],
                    IncludeItemTypes = [BaseItemKind.Movie],
                    IsVirtualItem = false,
                    OrderBy = [(ItemSortBy.SortName, SortOrder.Ascending)],
                    Parent = library,
                    StartIndex = startIndex,
                    Limit = pagesize,
                    Recursive = true
                });

                foreach (var movie in movies.OfType<Movie>())
                {
                    if (movie.PrimaryVersionId.HasValue)
                    {
                        continue;
                    }

                    if (!movie.ParentId.Equals(library.Id) && !movie.ParentId.Equals(Guid.Empty))
                    {
                        if (!folderMovies.TryGetValue(movie.ParentId, out var assignments))
                        {
                            assignments = [];
                            folderMovies.Add(movie.ParentId, assignments);
                        }

                        assignments.Add((movie.CollectionName, movie.GetProviderId(MetadataProvider.TmdbCollection)));
                    }

                    if (!string.IsNullOrEmpty(movie.CollectionName))
                    {
                        if (collectionNameMoviesMap.TryGetValue(movie.CollectionName, out var movieList))
                        {
                            movieList.Add(movie.Id);
                        }
                        else
                        {
                            collectionNameMoviesMap[movie.CollectionName] = new HashSet<Guid> { movie.Id };
                        }
                    }
                }

                if (movies.Count < pagesize)
                {
                    break;
                }

                startIndex += pagesize;
            }
        }

        var numComplete = 0;
        var count = collectionNameMoviesMap.Count;

        if (count == 0 && !folderMovies.Values.Any(movies => movies.Count >= 2 && movies.Any(movie => movie.ProviderId is not null)))
        {
            progress.Report(100);
            return;
        }

        var boxSets = _libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = [BaseItemKind.BoxSet],
            CollapseBoxSetItems = false,
            Recursive = true
        }).OfType<BoxSet>().ToList();

        foreach (var (collectionName, movieIds) in collectionNameMoviesMap)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var boxSet = boxSets.Find(b => b.Name == collectionName);
                if (boxSet is null)
                {
                    // won't automatically create collection if only one movie in it
                    if (movieIds.Count >= 2)
                    {
                        boxSet = await _collectionManager.CreateCollectionAsync(new CollectionCreationOptions
                        {
                            Name = collectionName,
                        }).ConfigureAwait(false);

                        boxSets.Add(boxSet);
                        await _collectionManager.AddToCollectionAsync(boxSet.Id, movieIds).ConfigureAwait(false);
                    }
                }
                else
                {
                    await _collectionManager.AddToCollectionAsync(boxSet.Id, movieIds).ConfigureAwait(false);
                }

                numComplete++;
                double percent = numComplete;
                percent /= count;
                percent *= 90;

                progress.Report(percent);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error refreshing {CollectionName} with {@MovieIds}", collectionName, movieIds);
            }
        }

        var collectionsByName = boxSets.ToLookup(boxSet => boxSet.Name, StringComparer.OrdinalIgnoreCase);
        var collectionsById = boxSets.ToLookup(boxSet => boxSet.GetProviderId(MetadataProvider.Tmdb), StringComparer.OrdinalIgnoreCase);
        foreach (var (folderId, movies) in folderMovies)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (movies.Count < 2
                || FindFolderCollection(movies, collectionsByName, collectionsById) is not { } boxSet
                || _libraryManager.GetItemById(folderId) is not Folder { IsLocked: false, IsFileProtocol: true } folder
                || folder.GetType() != typeof(Folder)
                || folder.IsRoot
                || folder.IsPhysicalRoot
                || folder.IsTopParent)
            {
                continue;
            }

            try
            {
                // A collection refresh may have finished after the post-scan query.
                var source = _libraryManager.GetItemById(boxSet.Id) as BoxSet ?? boxSet;
                await ApplyCollectionMetadataAsync(folder, source, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Error applying collection metadata to {FolderPath}", folder.Path);
            }
        }

        progress.Report(100);
    }

    private static BoxSet? FindFolderCollection(
        List<(string? Name, string? ProviderId)> movies,
        ILookup<string, BoxSet> collectionsByName,
        ILookup<string?, BoxSet> collectionsById)
    {
        BoxSet? match = null;
        string? matchedProviderId = null;
        var matches = 0;
        foreach (var (name, providerId) in movies)
        {
            if (string.IsNullOrWhiteSpace(name) && providerId is null)
            {
                continue;
            }

            if (providerId is not null && matchedProviderId is not null
                && !string.Equals(providerId, matchedProviderId, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            matchedProviderId ??= providerId;
            var candidates = providerId is not null && collectionsById.Contains(providerId)
                ? collectionsById[providerId]
                : collectionsByName[name ?? string.Empty].Where(boxSet =>
                    providerId is null || boxSet.GetProviderId(MetadataProvider.Tmdb) is null);
            var distinctCollections = candidates.Take(2).ToArray();
            if (distinctCollections.Length != 1 || (match is not null && !match.Id.Equals(distinctCollections[0].Id)))
            {
                return null;
            }

            match = distinctCollections[0];
            matches++;
        }

        return matches >= 2 && matches > movies.Count / 2 ? match : null;
    }

    private async Task ApplyCollectionMetadataAsync(Folder folder, BoxSet collection, CancellationToken cancellationToken)
    {
        var updateType = ItemUpdateType.None;
        if (!string.IsNullOrWhiteSpace(collection.Name)
            && !folder.LockedFields.Contains(MetadataField.Name)
            && (string.IsNullOrWhiteSpace(folder.Name) || string.Equals(folder.Name, folder.FileNameWithoutExtension, StringComparison.Ordinal))
            && !string.Equals(folder.Name, collection.Name, StringComparison.Ordinal))
        {
            folder.Name = collection.Name;
            updateType |= ItemUpdateType.MetadataImport;
        }

        foreach (var type in _collectionImageTypes)
        {
            var currentImage = folder.GetImageInfo(type, 0);
            var isGeneratedPrimary = type == ImageType.Primary && currentImage is not null
                && currentImage.DateModified == folder.GeneratedPrimaryImageDateModified;
            if ((currentImage is not null && !isGeneratedPrimary)
                || collection.GetImageInfo(type, 0) is not { IsLocalFile: true } image
                || MimeTypes.GetMimeType(image.Path, null) is not { } mimeType)
            {
                continue;
            }

            try
            {
                var stream = AsyncFile.OpenRead(image.Path);
                await using (stream.ConfigureAwait(false))
                {
                    await _providerManager.SaveImage(folder, stream, mimeType, type, 0, false, cancellationToken).ConfigureAwait(false);
                }

                if (isGeneratedPrimary)
                {
                    folder.GeneratedPrimaryImageDateModified = null;
                }

                updateType |= ItemUpdateType.ImageUpdate;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "Could not copy {ImageType} artwork from {Collection} to {FolderPath}", type, collection.Name, folder.Path);
            }
        }

        if (updateType != ItemUpdateType.None)
        {
            await folder.UpdateToRepositoryAsync(updateType, cancellationToken).ConfigureAwait(false);
        }
    }
}
