using System;
using System.Threading;
using System.Threading.Tasks;
using Emby.Server.Implementations.Library;
using Xunit;

namespace Jellyfin.Server.Implementations.Tests.Library;

public class LibraryScanGateTests
{
    [Fact]
    public async Task BeginScanAsync_NoPartialScan_StartsAtOnce()
    {
        var gate = new LibraryScanGate();

        using (await gate.BeginScanAsync(CancellationToken.None))
        {
            Assert.True(gate.IsScanRunning);
        }

        Assert.False(gate.IsScanRunning);
    }

    [Fact]
    public async Task TryBeginPartialScan_ScanRunning_IsRefused()
    {
        var gate = new LibraryScanGate();
        using var scan = await gate.BeginScanAsync(CancellationToken.None);

        Assert.Null(gate.TryBeginPartialScan());
    }

    [Fact]
    public async Task BeginScanAsync_PartialScansRunning_WaitsForAllOfThemAndRefusesNewOnes()
    {
        var gate = new LibraryScanGate();
        var first = gate.TryBeginPartialScan()!;
        var second = gate.TryBeginPartialScan()!;

        var scan = gate.BeginScanAsync(CancellationToken.None);
        Assert.True(gate.IsScanRunning);
        Assert.Null(gate.TryBeginPartialScan());

        first.Dispose();
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.False(scan.IsCompleted);

        second.Dispose();
        (await scan.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken)).Dispose();

        Assert.False(gate.IsScanRunning);
        using var afterScan = gate.TryBeginPartialScan();
        Assert.NotNull(afterScan);
    }

    [Fact]
    public async Task BeginScanAsync_CancelledWhileWaiting_LetsPartialScansStartAgain()
    {
        var gate = new LibraryScanGate();
        using var partialScan = gate.TryBeginPartialScan()!;
        using var cancellation = new CancellationTokenSource();

        var scan = gate.BeginScanAsync(cancellation.Token);
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => scan);
        Assert.False(gate.IsScanRunning);
        using var next = gate.TryBeginPartialScan();
        Assert.NotNull(next);
    }

    [Fact]
    public void PartialScan_DisposedTwice_EndsOnce()
    {
        var gate = new LibraryScanGate();
        var partialScan = gate.TryBeginPartialScan()!;
        using var other = gate.TryBeginPartialScan()!;

        partialScan.Dispose();
        partialScan.Dispose();

        // The other partial scan still holds the scan back
        Assert.False(gate.BeginScanAsync(CancellationToken.None).IsCompleted);
    }
}
