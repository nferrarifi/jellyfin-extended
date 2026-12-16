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
/// <para>The series' folder is scanned again, which picks up new and removed episode files, and the series is refreshed,
/// which runs <see cref="TmdbMissingEpisodeProvider"/> to add placeholders for episodes TMDb lists that have no file.
/// The series' TMDb listings are fetched anew for this, as the cached ones can be an hour old.</para>
/// <para>A check runs in the background: whoever asked for it can stop waiting, as when the page that asked is
/// closed, and the check still finishes. Asking again while it runs waits for the same check. A check is a partial
/// scan (<see cref="ILibraryManager.TryBeginPartialScan"/>), so it never overlaps a library scan.</para>
/// </remarks>
public class EpisodeReleaseChecker : IEpisodeReleaseChecker, IDisposable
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

    private readonly CancellationTokenSource _stopping = new();
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _lastChecks = new();
    private readonly Dictionary<Guid, Task<EpisodeReleaseCheckResult>> _runningChecks = [];
    private bool _disposed;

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
    public Task<EpisodeReleaseCheckResult> CheckAsync(Series series, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(series);
        ObjectDisposedException.ThrowIf(_disposed, this);

        Task<EpisodeReleaseCheckResult>? check;
        lock (_runningChecks)
        {
            _runningChecks.TryGetValue(series.Id, out check);
        }

        if (check is null)
        {
            // A series whose folder cannot be reached, such as on a drive that is not connected, would lose its
            // episodes to the scan.
            if (string.IsNullOrEmpty(series.Path) || !_fileSystem.DirectoryExists(series.Path))
            {
                return Task.FromResult(EpisodeReleaseCheckResult.Skipped);
            }

            lock (_runningChecks)
            {
                // Looked up again, as a check may have started or finished while the folder was looked at
                if (!_runningChecks.TryGetValue(series.Id, out check))
                {
                    if (WasCheckedRecently(series.Id))
                    {
                        return Task.FromResult(EpisodeReleaseCheckResult.Skipped);
                    }

                    // A running library scan reaches the series itself
                    var partialScan = _libraryManager.TryBeginPartialScan();
                    if (partialScan is null)
                    {
                        return Task.FromResult(EpisodeReleaseCheckResult.Skipped);
                    }

                    RememberCheck(series.Id);
                    var stoppingToken = _stopping.Token;
                    check = Task.Run(() => RunCheckAsync(series, partialScan, stoppingToken), CancellationToken.None);
                    _runningChecks[series.Id] = check;
                }
            }
        }

        // Only the wait is cancelled: the check goes on
        return check.WaitAsync(cancellationToken);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Stops the checks that are running.
    /// </summary>
    /// <param name="disposing">Whether this is called from <see cref="Dispose()"/>.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (_disposed)
        {
            return;
        }

        if (disposing)
        {
            _stopping.Cancel();
            _stopping.Dispose();
        }

        _disposed = true;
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

    private async Task<EpisodeReleaseCheckResult> RunCheckAsync(Series series, IDisposable partialScan, CancellationToken cancellationToken)
    {
        try
        {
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
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The server is shutting down
            _lastChecks.TryRemove(series.Id, out _);
            return EpisodeReleaseCheckResult.Skipped;
        }
#pragma warning disable CA1031 // Do not catch general exception types
        catch (Exception ex)
#pragma warning restore CA1031
        {
            // Nobody may be waiting for the check anymore, so the failure is logged here. The next request can try
            // again instead of waiting out the interval.
            _logger.LogError(ex, "Checking {SeriesName} for released episodes failed", series.Name);
            _lastChecks.TryRemove(series.Id, out _);
            return EpisodeReleaseCheckResult.Skipped;
        }
        finally
        {
            partialScan.Dispose();
            lock (_runningChecks)
            {
                _runningChecks.Remove(series.Id);
            }
        }
    }

    private void RememberCheck(Guid seriesId)
    {
        var now = _timeProvider.GetUtcNow();
        foreach (var (id, lastCheck) in _lastChecks)
        {
            if (now - lastCheck >= CheckInterval)
            {
                _lastChecks.TryRemove(id, out _);
            }
        }

        _lastChecks[seriesId] = now;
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
