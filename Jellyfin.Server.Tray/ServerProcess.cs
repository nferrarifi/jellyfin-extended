using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.Versioning;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Jellyfin.Server.Tray;

/// <summary>
/// Runs a console program, such as the Jellyfin server, without a window.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class ServerProcess : IDisposable
{
    private readonly string _fileName;
    private readonly IReadOnlyList<string> _arguments;
    private Process? _process;

    /// <summary>
    /// Initializes a new instance of the <see cref="ServerProcess"/> class.
    /// </summary>
    /// <param name="fileName">The path of the program.</param>
    /// <param name="arguments">The arguments to start it with.</param>
    public ServerProcess(string fileName, IReadOnlyList<string> arguments)
    {
        _fileName = fileName;
        _arguments = arguments;
    }

    /// <summary>
    /// Gets or sets the action called with every line the program writes. It is called on a background thread.
    /// </summary>
    public Action<string>? OutputReceived { get; set; }

    /// <summary>
    /// Gets or sets the action called when the program ends. It is called on a background thread.
    /// </summary>
    public Action? Exited { get; set; }

    /// <summary>
    /// Gets a value indicating whether the program is running.
    /// </summary>
    public bool IsRunning { get; private set; }

    /// <summary>
    /// Stops a process cleanly, or forcibly when it does not stop in time.
    /// </summary>
    /// <param name="process">The process.</param>
    /// <param name="timeout">How long to wait for it to stop by itself.</param>
    /// <returns><c>true</c> when it stopped by itself.</returns>
    public static async Task<bool> StopAsync(Process process, TimeSpan timeout)
    {
        if (process.HasExited)
        {
            return true;
        }

        if (ConsoleSignal.SendCtrlC(process.Id))
        {
            using var cancellation = new CancellationTokenSource(timeout);
            try
            {
                await process.WaitForExitAsync(cancellation.Token).ConfigureAwait(false);
                return true;
            }
            catch (OperationCanceledException)
            {
                // It did not stop in time
            }
        }

        process.Kill(entireProcessTree: true);
        await process.WaitForExitAsync().ConfigureAwait(false);
        return false;
    }

    /// <summary>
    /// Starts the program.
    /// </summary>
    public void Start()
    {
        if (IsRunning)
        {
            return;
        }

        _process?.Dispose();

        var startInfo = new ProcessStartInfo(_fileName, _arguments)
        {
            WorkingDirectory = Path.GetDirectoryName(_fileName),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        process.OutputDataReceived += OnDataReceived;
        process.ErrorDataReceived += OnDataReceived;
        process.Exited += OnExited;
        _process = process;

        ConsoleSignal.StopIgnoringCtrlC();
        IsRunning = true;
        try
        {
            process.Start();
        }
        catch
        {
            IsRunning = false;
            throw;
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
    }

    /// <summary>
    /// Stops the program cleanly, or forcibly when it does not stop in time.
    /// </summary>
    /// <param name="timeout">How long to wait for it to stop by itself.</param>
    /// <returns><c>true</c> when it stopped by itself or was not running.</returns>
    public Task<bool> StopAsync(TimeSpan timeout)
        => IsRunning && _process is not null ? StopAsync(_process, timeout) : Task.FromResult(true);

    /// <inheritdoc />
    public void Dispose()
    {
        _process?.Dispose();
        _process = null;
    }

    private void OnDataReceived(object sender, DataReceivedEventArgs e)
    {
        if (e.Data is not null)
        {
            OutputReceived?.Invoke(e.Data);
        }
    }

    private void OnExited(object? sender, EventArgs e)
    {
        IsRunning = false;
        Exited?.Invoke();
    }
}
