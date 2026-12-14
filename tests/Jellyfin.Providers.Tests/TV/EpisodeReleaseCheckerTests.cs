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
    }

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
        _libraryManager.SetupGet(l => l.IsScanRunning).Returns(true);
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
    public async Task CheckAsync_CheckAlreadyRunning_IsSkipped()
    {
        SetContents([], []);
        var release = new TaskCompletionSource();
        var checker = CreateChecker(release.Task);

        var first = checker.CheckAsync(_series, CancellationToken.None);
        var second = await checker.CheckAsync(_series, CancellationToken.None);
        release.SetResult();

        Assert.Equal(EpisodeReleaseCheckResult.Skipped, second);
        Assert.Equal(EpisodeReleaseCheckResult.Unchanged, await first);
        Assert.Equal(1, checker.Rescans);
    }

    [Fact]
    public async Task CheckAsync_FailedCheck_CanBeRetriedAtOnce()
    {
        SetContents([], []);
        var checker = CreateChecker(Task.FromException(new InvalidOperationException("scan failed")));

        await Assert.ThrowsAsync<InvalidOperationException>(() => checker.CheckAsync(_series, CancellationToken.None));

        checker.RescanTask = Task.CompletedTask;
        Assert.Equal(EpisodeReleaseCheckResult.Unchanged, await checker.CheckAsync(_series, CancellationToken.None));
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

        public Task RescanTask { get; set; } = Task.CompletedTask;

        public int Rescans { get; private set; }

        protected override Task RescanAsync(Series series, CancellationToken cancellationToken)
        {
            Rescans++;
            return RescanTask;
        }
    }

    private sealed class ManualClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
