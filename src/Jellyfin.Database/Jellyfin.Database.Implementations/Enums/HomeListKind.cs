namespace Jellyfin.Database.Implementations.Enums;

/// <summary>
/// The home page lists a user can remove items from.
/// </summary>
public enum HomeListKind
{
    /// <summary>
    /// The items in progress, which <c>UserItems/Resume</c> returns.
    /// </summary>
    ContinueWatching = 0,

    /// <summary>
    /// The episodes to watch next, which <c>Shows/NextUp</c> returns.
    /// </summary>
    NextUp = 1
}
