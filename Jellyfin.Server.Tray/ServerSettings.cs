using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using System.Xml.Linq;

namespace Jellyfin.Server.Tray;

/// <summary>
/// Works out how to start the server, and where it can be opened from this computer.
/// </summary>
internal static class ServerSettings
{
    private const int DefaultPort = 8096;
    private const string ConfigPathMessage = "Config directory path: ";

    /// <summary>
    /// Gets the arguments for the server: the given ones, plus the ffmpeg that is bundled with it
    /// unless another one was asked for.
    /// </summary>
    /// <param name="directory">The directory of the server.</param>
    /// <param name="arguments">The arguments given by the user.</param>
    /// <returns>The arguments to start the server with.</returns>
    public static IReadOnlyList<string> GetArguments(string directory, IReadOnlyList<string> arguments)
    {
        var result = new List<string>(arguments);
        var ffmpeg = Path.Combine(directory, "ffmpeg.exe");
        var hasFfmpegArgument = result.Exists(a =>
            a.Equals("--ffmpeg", StringComparison.Ordinal) || a.StartsWith("--ffmpeg=", StringComparison.Ordinal));
        if (!hasFfmpegArgument && File.Exists(ffmpeg))
        {
            result.Add("--ffmpeg");
            result.Add(ffmpeg);
        }

        return result;
    }

    /// <summary>
    /// Reads the configuration directory from a line of the server's log.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <returns>The directory, or <c>null</c> when the line is about something else.</returns>
    public static string? GetConfigDirectory(string line)
    {
        var index = line.IndexOf(ConfigPathMessage, StringComparison.Ordinal);
        return index < 0 ? null : line[(index + ConfigPathMessage.Length)..].Trim();
    }

    /// <summary>
    /// Gets the address of the server, using its network settings when they can be read.
    /// </summary>
    /// <param name="configDirectory">The server's configuration directory, if known.</param>
    /// <returns>The address.</returns>
    public static Uri GetUrl(string? configDirectory)
    {
        var port = DefaultPort;
        var baseUrl = string.Empty;

        try
        {
            var path = configDirectory is null ? null : Path.Combine(configDirectory, "network.xml");
            if (File.Exists(path))
            {
                var root = XDocument.Load(path).Root;
                if (int.TryParse(root?.Element("InternalHttpPort")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
                    && value is > 0 and <= 65535)
                {
                    port = value;
                }

                baseUrl = root?.Element("BaseUrl")?.Value.Trim().Trim('/') ?? string.Empty;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException)
        {
            // The defaults are right unless they were changed
        }

        return new UriBuilder(Uri.UriSchemeHttp, "localhost", port, baseUrl).Uri;
    }
}
