using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;

namespace Jellyfin.Server.Tray;

/// <summary>
/// Sends Ctrl+C to console programs that run without a window, which is how they are asked to shut down cleanly.
/// </summary>
[SupportedOSPlatform("windows")]
internal static partial class ConsoleSignal
{
    private const uint CtrlCEvent = 0;

    private static readonly Lock _lock = new();

    /// <summary>
    /// Sends Ctrl+C to the console of a process.
    /// </summary>
    /// <param name="processId">The id of the process.</param>
    /// <returns><c>true</c> when the signal was sent.</returns>
    public static bool SendCtrlC(int processId)
    {
        lock (_lock)
        {
            // Ctrl+C reaches every process on a console, and a process can only be on one
            FreeConsole();
            if (!AttachConsole((uint)processId))
            {
                return false;
            }

            try
            {
                // This process is on that console now too, and must not be stopped by its own signal
                return SetConsoleCtrlHandler(0, true) && GenerateConsoleCtrlEvent(CtrlCEvent, 0);
            }
            finally
            {
                FreeConsole();
            }
        }
    }

    /// <summary>
    /// Makes this process react to Ctrl+C again. New processes inherit whether it is ignored, so this
    /// has to be called before starting one that should be stopped with <see cref="SendCtrlC"/>.
    /// </summary>
    public static void StopIgnoringCtrlC()
    {
        lock (_lock)
        {
            SetConsoleCtrlHandler(0, false);
        }
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AttachConsole(uint processId);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool FreeConsole();

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GenerateConsoleCtrlEvent(uint ctrlEvent, uint processGroupId);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetConsoleCtrlHandler(nint handler, [MarshalAs(UnmanagedType.Bool)] bool add);
}
