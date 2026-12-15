using System;
using System.IO;

namespace Jellyfin.Server.Tray;

/// <summary>
/// Where this app keeps its own files. The server keeps its data elsewhere.
/// </summary>
internal static class AppPaths
{
    /// <summary>
    /// Gets the directory of this app's files.
    /// </summary>
    public static string DataDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Jellyfin.Tray");

    /// <summary>
    /// Gets the directory of the app window's browser profile, with its sign-ins and cache.
    /// </summary>
    public static string BrowserProfileDirectory { get; } = Path.Combine(DataDirectory, "WebView2");

    /// <summary>
    /// Gets the file that keeps the size and position of the app window.
    /// </summary>
    public static string WindowPlacementFile { get; } = Path.Combine(DataDirectory, "window.txt");

    /// <summary>
    /// Gets the file that keeps the settings from the tray menu.
    /// </summary>
    public static string SettingsFile { get; } = Path.Combine(DataDirectory, "settings.json");
}
