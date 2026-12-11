using System;
using Microsoft.Win32;

namespace Jellyfin.Server.Tray;

/// <summary>
/// Controls whether this app starts when the user signs in to Windows.
/// </summary>
internal static class WindowsStartup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Jellyfin.Tray";

    private static string Command => $"\"{Environment.ProcessPath}\"";

    /// <summary>
    /// Gets a value indicating whether this copy of the app starts with Windows.
    /// </summary>
    /// <returns><c>true</c> when it does.</returns>
    public static bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return string.Equals(key?.GetValue(ValueName) as string, Command, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Sets whether this copy of the app starts with Windows.
    /// </summary>
    /// <param name="enabled">Whether it should.</param>
    public static void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled)
        {
            key.SetValue(ValueName, Command);
        }
        else
        {
            key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }
}
