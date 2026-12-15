using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;

namespace Jellyfin.Server.Tray;

/// <summary>
/// The size and position of the app window, kept between runs.
/// </summary>
/// <param name="Bounds">The size and position of the window when it is not maximized.</param>
/// <param name="IsMaximized">Whether the window is maximized.</param>
internal sealed record WindowPlacement(Rectangle Bounds, bool IsMaximized)
{
    /// <summary>
    /// How much of the window has to be on a screen for it to be put back where it was, in each direction.
    /// </summary>
    private const int MinVisibleSize = 100;

    /// <summary>
    /// Reads a placement saved with <see cref="ToString"/>.
    /// </summary>
    /// <param name="text">The saved text.</param>
    /// <returns>The placement, or <c>null</c> when the text is not one.</returns>
    public static WindowPlacement? Parse(string? text)
    {
        var parts = text?.Trim().Split(',');
        if (parts is not { Length: 5 })
        {
            return null;
        }

        var numbers = new int[4];
        for (var i = 0; i < numbers.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out numbers[i]))
            {
                return null;
            }
        }

        if (numbers[2] <= 0 || numbers[3] <= 0 || !bool.TryParse(parts[4], out var isMaximized))
        {
            return null;
        }

        return new WindowPlacement(new Rectangle(numbers[0], numbers[1], numbers[2], numbers[3]), isMaximized);
    }

    /// <summary>
    /// Reads the placement saved in a file.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <returns>The placement, or <c>null</c> when there is none or it cannot be read.</returns>
    public static WindowPlacement? Load(string path)
    {
        try
        {
            return File.Exists(path) ? Parse(File.ReadAllText(path)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Saves the placement in a file. A placement that cannot be saved is only forgotten.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    public void Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, ToString());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The window opens at its default place next time
        }
    }

    /// <summary>
    /// Gets a value indicating whether enough of the window would be on one of the screens for the user to
    /// reach it. A screen it was on may have been unplugged since.
    /// </summary>
    /// <param name="workingAreas">The working areas of the screens.</param>
    /// <returns><c>true</c> when the window can be put back where it was.</returns>
    public bool IsVisibleOn(IEnumerable<Rectangle> workingAreas)
    {
        ArgumentNullException.ThrowIfNull(workingAreas);

        foreach (var area in workingAreas)
        {
            var visible = Rectangle.Intersect(area, Bounds);
            if (visible.Width >= Math.Min(MinVisibleSize, Bounds.Width)
                && visible.Height >= Math.Min(MinVisibleSize, Bounds.Height))
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc />
    public override string ToString()
        => string.Create(
            CultureInfo.InvariantCulture,
            $"{Bounds.X},{Bounds.Y},{Bounds.Width},{Bounds.Height},{IsMaximized}");
}
