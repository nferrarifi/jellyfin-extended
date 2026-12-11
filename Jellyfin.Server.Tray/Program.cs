using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace Jellyfin.Server.Tray;

/// <summary>
/// The entry point of the tray app.
/// </summary>
internal static class Program
{
    private const string InstanceName = @"Local\Jellyfin.Tray";

    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        // Opening the app again shows the window of the one that is already running
        using var showWindow = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName, out var isFirstInstance);
        if (!isFirstInstance)
        {
            showWindow.Set();
            return;
        }

        var directory = AppContext.BaseDirectory;
        var serverPath = Path.Combine(directory, "jellyfin.exe");
        if (!File.Exists(serverPath))
        {
            MessageBox.Show(
                $"The Jellyfin server was not found at:\n{serverPath}\n\nPublish this project to get a folder with everything it needs.",
                "Jellyfin",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return;
        }

        using var context = new TrayContext(serverPath, ServerSettings.GetArguments(directory, args));
        var registration = ThreadPool.RegisterWaitForSingleObject(
            showWindow,
            (_, _) => context.ShowLogWindow(),
            null,
            Timeout.Infinite,
            executeOnlyOnce: false);

        Application.Run(context);
        registration.Unregister(null);
    }
}
