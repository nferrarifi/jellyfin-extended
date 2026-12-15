using System;
using System.IO;
using System.Text.Json;

namespace Jellyfin.Server.Tray;

/// <summary>
/// The settings that can be changed from the tray menu, kept between runs.
/// </summary>
internal sealed class TraySettings
{
    private static readonly JsonSerializerOptions _jsonOptions = new() { WriteIndented = true };

    /// <summary>
    /// Gets or sets a value indicating whether the app window shows the back, forward, reload and home buttons.
    /// </summary>
    public bool ShowNavigationButtons { get; set; } = true;

    /// <summary>
    /// Reads the settings from a file.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <returns>The settings, or the defaults when there are none or they cannot be read.</returns>
    public static TraySettings Load(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                return JsonSerializer.Deserialize<TraySettings>(File.ReadAllText(path), _jsonOptions) ?? new TraySettings();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // A damaged file is replaced the next time a setting changes
        }

        return new TraySettings();
    }

    /// <summary>
    /// Saves the settings in a file.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <returns><c>true</c> when they were saved.</returns>
    public bool Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(this, _jsonOptions));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
