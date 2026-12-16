using System;
using System.Drawing;
using System.Globalization;

namespace Jellyfin.Server.Tray;

/// <summary>
/// Reads the theme color the web client gives in its <c>theme-color</c> meta tag, and picks what goes with it.
/// </summary>
internal static class ThemeColors
{
    /// <summary>
    /// Gets the color of the web client's default dark theme, used until the client gives its own.
    /// </summary>
    public static Color Default { get; } = Color.FromArgb(32, 32, 32);

    /// <summary>
    /// Reads a CSS color written as <c>#rgb</c>, <c>#rrggbb</c>, <c>#rrggbbaa</c>, <c>rgb(r, g, b)</c> or
    /// <c>rgba(r, g, b, a)</c>. Transparency is left out, as a title bar cannot have any.
    /// </summary>
    /// <param name="value">The color.</param>
    /// <param name="color">The color read.</param>
    /// <returns><c>true</c> when the color could be read.</returns>
    public static bool TryParse(string? value, out Color color)
    {
        color = Color.Empty;
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        if (text.StartsWith('#'))
        {
            return TryParseHex(text.AsSpan(1), out color);
        }

        var open = text.IndexOf('(', StringComparison.Ordinal);
        if (open < 0 || !text.EndsWith(')'))
        {
            return false;
        }

        var function = text[..open].Trim();
        if (!function.Equals("rgb", StringComparison.OrdinalIgnoreCase) && !function.Equals("rgba", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var parts = text[(open + 1)..^1].Split([',', ' ', '/'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length is < 3 or > 4
            || !TryParseChannel(parts[0], out var red)
            || !TryParseChannel(parts[1], out var green)
            || !TryParseChannel(parts[2], out var blue))
        {
            return false;
        }

        color = Color.FromArgb(red, green, blue);
        return true;
    }

    /// <summary>
    /// Gets a value indicating whether a color is dark, so light text and window buttons go on it.
    /// </summary>
    /// <param name="color">The color.</param>
    /// <returns><c>true</c> when it is dark.</returns>
    public static bool IsDark(Color color)
    {
        // Relative luminance, as WCAG defines it
        static double Linear(int channel)
        {
            var c = channel / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        var luminance = (0.2126 * Linear(color.R)) + (0.7152 * Linear(color.G)) + (0.0722 * Linear(color.B));

        // Where black and white text have the same contrast
        return luminance < 0.179;
    }

    private static bool TryParseHex(ReadOnlySpan<char> hex, out Color color)
    {
        color = Color.Empty;
        if (hex.Length is 3 or 4)
        {
            Span<char> expanded = stackalloc char[6];
            for (var i = 0; i < 3; i++)
            {
                expanded[i * 2] = hex[i];
                expanded[(i * 2) + 1] = hex[i];
            }

            return TryParseHex(expanded, out color);
        }

        if ((hex.Length is not 6 and not 8)
            || !int.TryParse(hex[..6], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgb))
        {
            return false;
        }

        if (hex.Length == 8 && !int.TryParse(hex[6..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out _))
        {
            return false;
        }

        color = Color.FromArgb((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
        return true;
    }

    private static bool TryParseChannel(string text, out int value)
    {
        value = 0;
        if (text.EndsWith('%'))
        {
            if (!double.TryParse(text[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var percent))
            {
                return false;
            }

            value = (int)Math.Round(Math.Clamp(percent, 0, 100) * 255 / 100, MidpointRounding.AwayFromZero);
            return true;
        }

        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            return false;
        }

        value = (int)Math.Round(Math.Clamp(number, 0, 255), MidpointRounding.AwayFromZero);
        return true;
    }
}
