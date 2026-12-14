using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.IO;
using MediaBrowser.Providers.Plugins.Tmdb;
using MediaBrowser.Providers.Plugins.Tmdb.TV;
using Microsoft.Extensions.Logging;

namespace MediaBrowser.Providers.TV;

/// <summary>
/// Brings one series up to date the way a library scan would, so episodes released since the last scan show up
/// when the series is opened instead of after the next scheduled scan.
/// </summary>
/// <remarks>
/// The series' folder is scanned again, which picks up new and removed episode files, and the series is refreshed,
/// which runs <see cref="TmdbMissingEpisodeProvider"/> to add placeholders for episodes TMDb lists that have no file.
/// The series' TMDb listings are fetched anew for this, as the cached ones can be an hour old.
/// </remarks>
public class EpisodeReleaseChecker : IEpisodeReleaseChecker
{
    /// <summary>
    /// How long a series is left alone after it was checked.
    /// </summary>
    internal static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(15);

    private readonly ILibraryManager _libraryManager;
    private readonly IFileSystem _fileSystem;
    private readonly TmdbClientManager _tmdbClientManager;
    private readonly ILogger<EpisodeReleaseChecker> _logger;
    private readonly TimeProvider _timeProvider;

    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _lastChecks = new();
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> _locks = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="EpisodeReleaseChecker"/> class.
    /// </summary>
    /// <param name="libraryManager">The library manager.</param>
    /// <param name="fileSystem">The file system.</param>
    /// <param name="tmdbClientManager">The TMDb client manager.</param>
    /// <param name="logger">The logger.</param>
    public EpisodeReleaseChecker(
        ILibraryManager libraryManager,
        IFileSystem fileSystem,
        TmdbClientManager tmdbClientManager,
        ILogger<EpisodeReleaseChecker> logger)
        : this(libraryManager, fileSystem, tmdbClientManager, logger, TimeProvider.System)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="EpisodeReleaseChecker"/> class.
    /// </summary>
    /// <param name="libraryManager">The library manager.</param>
    /// <param name="fileSystem">The file system.</param>
    /// <param name="tmdbClientManager">The TMDb client manager.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="timeProvider">The clock the interval between checks is measured with.</param>
    internal EpisodeReleaseChecker(
        ILibraryManager libraryManager,
        IFileSystem fileSystem,
        TmdbClientManager tmdbClientManager,
        ILogger<EpisodeReleaseChecker> logger,
        TimeProvider timeProvider)
    {
        _libraryManager = libraryManager;
        _fileSystem = fileSystem;
        _tmdbClientManager = tmdbClientManager;
        _logger = logger;
        _timeProvider = timeProvider;
    }

    /// <inheritdoc />
    public async Task<EpisodeReleaseCheckResult> CheckAsync(Series series, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(series);

        // A running scan reaches the series itself, and refreshing it from two places at once could add the
        // same placeholder twice.
        if (_libraryManager.IsScanRunning || WasCheckedRecently(series.Id))
        {
            return EpisodeReleaseCheckResult.Skipped;
        }

        // A series whose folder cannot be reached, such as on a drive that is not connected, would lose its
        // episodes to the scan.
        if (string.IsNullOrEmpty(series.Path) || !_fileSystem.DirectoryExists(series.Path))
        {
            return EpisodeReleaseCheckResult.Skipped;
        }

        var gate = _locks.GetOrAdd(series.Id, _ => new SemaphoreSlim(1, 1));
        if (!await gate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
        {
            // Someone else is checking it right now
            return EpisodeReleaseCheckResult.Skipped;
        }

        try
        {
            // Checked again now that the lock is held, as a check may have finished in between
            if (WasCheckedRecently(series.Id))
            {
                return EpisodeReleaseCheckResult.Skipped;
            }

            _lastChecks[series.Id] = _timeProvider.GetUtcNow();

            var before = GetContents(series);
            await RescanAsync(series, cancellationToken).ConfigureAwait(false);
            var after = GetContents(series);

            if (before.SetEquals(after))
            {
                return EpisodeReleaseCheckResult.Unchanged;
            }

            _logger.LogInformation("Checking {SeriesName} for released episodes changed its seasons or episodes", series.Name);
            return EpisodeReleaseCheckResult.Changed;
        }
        catch
        {
            // Let the next request try again instead of waiting out the interval
            _lastChecks.TryRemove(series.Id, out _);
            throw;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Scans the series' folder and refreshes it, as a library scan does for each series.
    /// </summary>
    /// <param name="series">The series.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the series is up to date.</returns>
    protected virtual Task RescanAsync(Series series, CancellationToken cancellationToken)
    {
        var tmdbId = series.GetProviderId(MetadataProvider.Tmdb);
        if (int.TryParse(tmdbId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seriesTmdbId) && seriesTmdbId > 0)
        {
            _tmdbClientManager.ForgetSeriesListings(seriesTmdbId, series.GetProviderId(TmdbEpisodeGroupId.ProviderKey));
        }

        // Validating the children also refreshes the series, which runs the missing episode provider, and then
        // its seasons and episodes, which gives new episode files their metadata.
        return series.ValidateChildren(
            new Progress<double>(),
            new MetadataRefreshOptions(new DirectoryService(_fileSystem)),
            recursive: true,
            cancellationToken: cancellationToken);
    }

    private bool WasCheckedRecently(Guid seriesId)
        => _lastChecks.TryGetValue(seriesId, out var lastCheck)
            && _timeProvider.GetUtcNow() - lastCheck < CheckInterval;

    /// <summary>
    /// Lists what the series holds, in the terms the episode lists show it: which seasons and episodes there are,
    /// whether each one has a file, and its title and air date.
    /// </summary>
    private HashSet<ContentEntry> GetContents(Series series)
    {
        var items = _libraryManager.GetItemList(new InternalItemsQuery
        {
            AncestorIds = [series.Id],
            IncludeItemTypes = [BaseItemKind.Season, BaseItemKind.Episode],
            DtoOptions = new DtoOptions(false)
        });

        return items
            .Select(i => new ContentEntry(i.Id, i.IsVirtualItem, i.ParentIndexNumber, i.IndexNumber, i.Name, i.PremiereDate))
            .ToHashSet();
    }

    private readonly record struct ContentEntry(
        Guid Id,
        bool IsVirtualItem,
        int? ParentIndexNumber,
        int? IndexNumber,
        string? Name,
        DateTime? PremiereDate);
}
