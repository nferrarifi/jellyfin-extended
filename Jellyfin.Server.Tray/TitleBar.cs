using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace Jellyfin.Server.Tray;

/// <summary>
/// Colors a window's title bar. Windows 11 takes any color. Windows 10 only switches between its dark and light
/// title bars, so it gets whichever goes with the color.
/// </summary>
internal static partial class TitleBar
{
    // Values of DWMWINDOWATTRIBUTE
    private const int UseImmersiveDarkMode = 20;
    private const int CaptionColor = 35;
    private const int TextColor = 36;

    /// <summary>
    /// Colors a window's title bar, and its text and buttons to go with it.
    /// </summary>
    /// <param name="window">The window's handle.</param>
    /// <param name="color">The color.</param>
    public static void Apply(IntPtr window, Color color)
    {
        if (window == IntPtr.Zero)
        {
            return;
        }

        var isDark = ThemeColors.IsDark(color);
        var useDarkMode = isDark ? 1 : 0;
        var caption = ToColorRef(color);
        var text = ToColorRef(isDark ? Color.White : Color.Black);

        // Each one is left as it was when this Windows does not have it
        _ = DwmSetWindowAttribute(window, UseImmersiveDarkMode, ref useDarkMode, sizeof(int));
        _ = DwmSetWindowAttribute(window, CaptionColor, ref caption, sizeof(int));
        _ = DwmSetWindowAttribute(window, TextColor, ref text, sizeof(int));
    }

    /// <summary>
    /// Gets a color as a Windows COLORREF, which is 0x00BBGGRR.
    /// </summary>
    /// <param name="color">The color.</param>
    /// <returns>The COLORREF.</returns>
    internal static int ToColorRef(Color color) => color.R | (color.G << 8) | (color.B << 16);

    [LibraryImport("dwmapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
