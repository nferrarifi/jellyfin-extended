using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.IO;
using MediaBrowser.Providers.TV;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Providers.Tests.TV;

public class EpisodeReleaseCheckerTests
{
    private const string SeriesPath = "/media/Shows/Frieren";

    private readonly Mock<ILibraryManager> _libraryManager = new();
    private readonly Mock<IFileSystem> _fileSystem = new();
    private readonly ManualClock _clock = new();
    private readonly Series _series = new() { Id = Guid.NewGuid(), Name = "Frieren", Path = SeriesPath };

    public EpisodeReleaseCheckerTests()
    {
        _fileSystem.Setup(f => f.DirectoryExists(SeriesPath)).Returns(true);
        _libraryManager.Setup(l => l.TryBeginPartialScan()).Returns(() => new PartialScan(this));
    }

    private int OpenPartialScans { get; set; }

    [Fact]
    public async Task CheckAsync_NewEpisodeAppears_ReturnsChanged()
    {
        var existing = Episode(1, isVirtual: false);
        var released = Episode(2, isVirtual: true);
        SetContents([existing], [existing, released]);
        var checker = CreateChecker();

        var result = await checker.CheckAsync(_series, CancellationToken.None);

        Assert.Equal(EpisodeReleaseCheckResult.Changed, result);
        Assert.Equal(1, checker.Rescans);
    }

    [Fact]
    public async Task CheckAsync_PlaceholderGetsItsFile_ReturnsChanged()
    {
        var id = Guid.NewGuid();
        SetContents([Episode(2, isVirtual: true, id)], [Episode(2, isVirtual: false, id)]);

        var result = await CreateChecker().CheckAsync(_series, CancellationToken.None);

        Assert.Equal(EpisodeReleaseCheckResult.Changed, result);
    }

    [Fact]
    public async Task CheckAsync_NothingNew_ReturnsUnchanged()
    {
        var episode = Episode(1, isVirtual: false);
        SetContents([episode], [episode]);

        var result = await CreateChecker().CheckAsync(_series, CancellationToken.None);

        Assert.Equal(EpisodeReleaseCheckResult.Unchanged, result);
    }

    [Fact]
    public async Task CheckAsync_CheckedRecently_IsSkippedUntilTheIntervalPasses()
    {
        SetContents([], []);
        var checker = CreateChecker();

        Assert.Equal(EpisodeReleaseCheckResult.Unchanged, await checker.CheckAsync(_series, CancellationToken.None));

        _clock.Advance(EpisodeReleaseChecker.CheckInterval - TimeSpan.FromSeconds(1));
        Assert.Equal(EpisodeReleaseCheckResult.Skipped, await checker.CheckAsync(_series, CancellationToken.None));

        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(EpisodeReleaseCheckResult.Unchanged, await checker.CheckAsync(_series, CancellationToken.None));
        Assert.Equal(2, checker.Rescans);
    }

    [Fact]
    public async Task CheckAsync_OtherSeries_IsNotThrottledByThisOne()
    {
        SetContents([], []);
        var other = new Series { Id = Guid.NewGuid(), Name = "Other", Path = SeriesPath };
        var checker = CreateChecker();

        await checker.CheckAsync(_series, CancellationToken.None);

        Assert.Equal(EpisodeReleaseCheckResult.Unchanged, await checker.CheckAsync(other, CancellationToken.None));
    }

    [Fact]
    public async Task CheckAsync_ScanRunning_IsSkipped()
    {
        _libraryManager.Setup(l => l.TryBeginPartialScan()).Returns((IDisposable?)null);
        var checker = CreateChecker();

        Assert.Equal(EpisodeReleaseCheckResult.Skipped, await checker.CheckAsync(_series, CancellationToken.None));
        Assert.Equal(0, checker.Rescans);
    }

    [Fact]
    public async Task CheckAsync_FolderUnreachable_IsSkipped()
    {
        _fileSystem.Setup(f => f.DirectoryExists(SeriesPath)).Returns(false);
        var checker = CreateChecker();

        Assert.Equal(EpisodeReleaseCheckResult.Skipped, await checker.CheckAsync(_series, CancellationToken.None));
        Assert.Equal(0, checker.Rescans);
    }

    [Fact]
    public async Task CheckAsync_CheckAlreadyRunning_WaitsForTheSameCheck()
    {
        var existing = Episode(1, isVirtual: false);
        SetContents([existing], [existing, Episode(2, isVirtual: true)]);
        var release = new TaskCompletionSource();
        var checker = CreateChecker(release.Task);

        var first = checker.CheckAsync(_series, CancellationToken.None);
        var second = checker.CheckAsync(_series, CancellationToken.None);
        release.SetResult();

        Assert.Equal(EpisodeReleaseCheckResult.Changed, await first);
        Assert.Equal(EpisodeReleaseCheckResult.Changed, await second);
        Assert.Equal(1, checker.Rescans);
    }

    [Fact]
    public async Task CheckAsync_CallerStopsWaiting_CheckStillFinishes()
    {
        var existing = Episode(1, isVirtual: false);
        SetContents([existing], [existing, Episode(2, isVirtual: true)]);
        var release = new TaskCompletionSource();
        var checker = CreateChecker(release.Task);
        using var cancellation = new CancellationTokenSource();

        var abandoned = checker.CheckAsync(_series, cancellation.Token);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => abandoned);

        // The check is still running: a new request waits for it and gets its outcome
        var next = checker.CheckAsync(_series, CancellationToken.None);
        release.SetResult();

        Assert.Equal(EpisodeReleaseCheckResult.Changed, await next);
        Assert.Equal(1, checker.Rescans);
        Assert.True(checker.RescanToken.CanBeCanceled);
        Assert.False(checker.RescanToken.IsCancellationRequested);
    }

    [Fact]
    public async Task CheckAsync_HoldsAPartialScanUntilItEnds()
    {
        SetContents([], []);
        var release = new TaskCompletionSource();
        var checker = CreateChecker(release.Task);

        var check = checker.CheckAsync(_series, CancellationToken.None);
        await WaitUntil(() => checker.Rescans == 1);
        Assert.Equal(1, OpenPartialScans);

        release.SetResult();
        await check;
        Assert.Equal(0, OpenPartialScans);
    }

    [Fact]
    public async Task CheckAsync_Disposed_StopsTheRunningCheck()
    {
        SetContents([], []);
        var checker = CreateChecker();
        checker.RescanTask = null;

        var check = checker.CheckAsync(_series, CancellationToken.None);
        await WaitUntil(() => checker.Rescans == 1);
        checker.Dispose();

        Assert.Equal(EpisodeReleaseCheckResult.Skipped, await check);
        Assert.Equal(0, OpenPartialScans);
    }

    [Fact]
    public async Task CheckAsync_FailedCheck_IsSkippedAndCanBeRetriedAtOnce()
    {
        SetContents([], []);
        var checker = CreateChecker(Task.FromException(new InvalidOperationException("scan failed")));

        Assert.Equal(EpisodeReleaseCheckResult.Skipped, await checker.CheckAsync(_series, CancellationToken.None));
        Assert.Equal(0, OpenPartialScans);

        checker.RescanTask = Task.CompletedTask;
        Assert.Equal(EpisodeReleaseCheckResult.Unchanged, await checker.CheckAsync(_series, CancellationToken.None));
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    private TestChecker CreateChecker(Task? rescanTask = null)
        => new(_libraryManager.Object, _fileSystem.Object, _clock) { RescanTask = rescanTask ?? Task.CompletedTask };

    private void SetContents(IReadOnlyList<BaseItem> before, IReadOnlyList<BaseItem> after)
    {
        var calls = 0;
        _libraryManager
            .Setup(l => l.GetItemList(It.IsAny<InternalItemsQuery>()))
            .Returns(() => calls++ % 2 == 0 ? before : after);
    }

    private static Episode Episode(int number, bool isVirtual, Guid? id = null) => new()
    {
        Id = id ?? Guid.NewGuid(),
        Name = "Episode " + number,
        ParentIndexNumber = 1,
        IndexNumber = number,
        IsVirtualItem = isVirtual,
        PremiereDate = new DateTime(2026, 1, number, 0, 0, 0, DateTimeKind.Utc)
    };

    private sealed class TestChecker : EpisodeReleaseChecker
    {
        public TestChecker(ILibraryManager libraryManager, IFileSystem fileSystem, TimeProvider timeProvider)
            : base(libraryManager, fileSystem, null!, NullLogger<EpisodeReleaseChecker>.Instance, timeProvider)
        {
        }

        /// <summary>
        /// Gets or sets what the rescan returns. When <c>null</c>, the rescan lasts until it is cancelled.
        /// </summary>
        public Task? RescanTask { get; set; } = Task.CompletedTask;

        public int Rescans { get; private set; }

        public CancellationToken RescanToken { get; private set; }

        protected override Task RescanAsync(Series series, CancellationToken cancellationToken)
        {
            RescanToken = cancellationToken;
            Rescans++;
            return RescanTask ?? Task.Delay(Timeout.Infinite, cancellationToken);
        }
    }

    private sealed class PartialScan : IDisposable
    {
        private EpisodeReleaseCheckerTests? _owner;

        public PartialScan(EpisodeReleaseCheckerTests owner)
        {
            _owner = owner;
            owner.OpenPartialScans++;
        }

        public void Dispose()
        {
            if (_owner is not null)
            {
                _owner.OpenPartialScans--;
                _owner = null;
            }
        }
    }

    private sealed class ManualClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
