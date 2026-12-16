using System;

namespace Jellyfin.Server.Tray;

/// <summary>
/// Decides which addresses the app window shows itself, and which ones go to the user's browser.
/// </summary>
internal static class ClientUrls
{
    /// <summary>
    /// Gets a value indicating whether an address belongs to the server, so the app window can show it.
    /// </summary>
    /// <param name="serverUrl">The address of the server.</param>
    /// <param name="url">The address to check.</param>
    /// <returns><c>true</c> when it is on the same server: the same scheme, host and port.</returns>
    public static bool IsServerUrl(Uri serverUrl, Uri? url)
    {
        ArgumentNullException.ThrowIfNull(serverUrl);

        return url is { IsAbsoluteUri: true }
            && string.Equals(url.Scheme, serverUrl.Scheme, StringComparison.OrdinalIgnoreCase)
            && string.Equals(url.IdnHost, serverUrl.IdnHost, StringComparison.OrdinalIgnoreCase)
            && url.Port == serverUrl.Port;
    }

    /// <summary>
    /// Gets a value indicating whether an address is one of the app window's own pages, such as the one shown
    /// while the server is starting.
    /// </summary>
    /// <param name="url">The address to check.</param>
    /// <returns><c>true</c> when it is.</returns>
    public static bool IsOwnPage(Uri? url)
        => url is { IsAbsoluteUri: true }
            && (url.Scheme.Equals("about", StringComparison.OrdinalIgnoreCase)
                || url.Scheme.Equals("data", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Gets a value indicating whether an address can be handed to the user's browser or mail app.
    /// Other kinds, such as files or other apps' links, are not opened.
    /// </summary>
    /// <param name="url">The address to check.</param>
    /// <returns><c>true</c> when it is a web page or an email address.</returns>
    public static bool CanOpenOutside(Uri? url)
        => url is { IsAbsoluteUri: true }
            && (url.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                || url.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
                || url.Scheme.Equals(Uri.UriSchemeMailto, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Gets a value indicating whether an address is a link for another app that the window may offer to open,
    /// such as a torrent client. The browser control asks the user first, as a browser does.
    /// </summary>
    /// <param name="url">The address to check.</param>
    /// <returns><c>true</c> when it is a magnet link.</returns>
    public static bool IsExternalAppLink(Uri? url)
        => url is { IsAbsoluteUri: true }
            && url.Scheme.Equals("magnet", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Reads an address given by the browser control.
    /// </summary>
    /// <param name="url">The address as text.</param>
    /// <returns>The address, or <c>null</c> when it is not a full address.</returns>
    public static Uri? Parse(string? url)
        => Uri.TryCreate(url, UriKind.Absolute, out var result) ? result : null;
}
