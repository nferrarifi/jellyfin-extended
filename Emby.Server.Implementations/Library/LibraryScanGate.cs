using System;
using System.Threading;
using System.Threading.Tasks;

namespace Emby.Server.Implementations.Library;

/// <summary>
/// Keeps library scans and partial scans apart. A partial scan is work that scans or refreshes part of the library
/// outside a library scan, such as checking one series for released episodes.
/// </summary>
/// <remarks>
/// Both reach the same items, and refreshing an item from two places at once can add the same child twice. A partial
/// scan cannot start while a library scan runs, and a library scan waits for the partial scans already running to end
/// before it starts.
/// </remarks>
public sealed class LibraryScanGate
{
    private readonly Lock _lock = new();
    private int _scans;
    private int _partialScans;
    private TaskCompletionSource? _partialScansEnded;

    /// <summary>
    /// Gets a value indicating whether a library scan is running or waiting to start.
    /// </summary>
    public bool IsScanRunning
    {
        get
        {
            lock (_lock)
            {
                return _scans > 0;
            }
        }
    }

    /// <summary>
    /// Starts a partial scan, unless a library scan is running.
    /// </summary>
    /// <returns>What ends the partial scan when it is disposed, or <c>null</c> when a library scan is running.</returns>
    public IDisposable? TryBeginPartialScan()
    {
        lock (_lock)
        {
            if (_scans > 0)
            {
                return null;
            }

            _partialScans++;
            return new Scope(EndPartialScan);
        }
    }

    /// <summary>
    /// Starts a library scan once the partial scans that are running have ended. New partial scans are refused from
    /// the moment this is called.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token, which stops the wait.</param>
    /// <returns>What ends the library scan when it is disposed.</returns>
    public async Task<IDisposable> BeginScanAsync(CancellationToken cancellationToken)
    {
        Task partialScansEnded;
        lock (_lock)
        {
            _scans++;
            if (_partialScans == 0)
            {
                partialScansEnded = Task.CompletedTask;
            }
            else
            {
                _partialScansEnded ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                partialScansEnded = _partialScansEnded.Task;
            }
        }

        try
        {
            await partialScansEnded.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            EndScan();
            throw;
        }

        return new Scope(EndScan);
    }

    private void EndScan()
    {
        lock (_lock)
        {
            _scans--;
        }
    }

    private void EndPartialScan()
    {
        TaskCompletionSource? ended = null;
        lock (_lock)
        {
            if (--_partialScans == 0)
            {
                ended = _partialScansEnded;
                _partialScansEnded = null;
            }
        }

        ended?.SetResult();
    }

    private sealed class Scope : IDisposable
    {
        private Action? _end;

        public Scope(Action end)
        {
            _end = end;
        }

        public void Dispose() => Interlocked.Exchange(ref _end, null)?.Invoke();
    }
}
