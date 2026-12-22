using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace Jellyfin.Server.Tray;

/// <summary>
/// Opens the folder of a library or an item in Explorer, when the web client asks for it.
/// </summary>
internal static class FolderLauncher
{
    /// <summary>
    /// What starts a message from the web client, followed by the path.
    /// </summary>
    public const string OpenFolderMessage = "jellyfin-tray:open-folder:";

    /// <summary>
    /// Works out what to open for a path the web client sent.
    /// </summary>
    /// <param name="path">The path from the message.</param>
    /// <param name="target">The full path to open, when there is one.</param>
    /// <param name="isFile">Whether it is a file, which is shown in its folder, and not a folder.</param>
    /// <returns><c>true</c> when it is a path to a file or folder that exists, on a drive or a network share.</returns>
    public static bool TryResolve(string? path, out string target, out bool isFile)
    {
        target = string.Empty;
        isFile = false;

        if (string.IsNullOrWhiteSpace(path) || path.Length > 1024)
        {
            return false;
        }

        // Device paths such as \\?\ and \\.\ are not library paths, and relative ones depend on this app's folder
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal)
            || path.StartsWith(@"\\.\", StringComparison.Ordinal)
            || !Path.IsPathFullyQualified(path))
        {
            return false;
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(path.Trim());
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }

        if (Directory.Exists(fullPath))
        {
            target = fullPath;
            return true;
        }

        if (File.Exists(fullPath))
        {
            target = fullPath;
            isFile = true;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Opens a path in Explorer, with a file selected in its folder.
    /// </summary>
    /// <param name="path">The path from the web client's message.</param>
    /// <returns><c>true</c> when Explorer was started.</returns>
    public static bool Open(string? path)
    {
        if (!TryResolve(path, out var target, out var isFile))
        {
            return false;
        }

        // The path is handed to Explorer and never to a shell. It can't hold quotes, which Windows doesn't allow in names.
        var arguments = isFile ? $"/select,\"{target}\"" : $"\"{target}\"";
        try
        {
            using var process = Process.Start(new ProcessStartInfo("explorer.exe", arguments) { UseShellExecute = false });
            return true;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }
}
