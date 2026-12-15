namespace MediaBrowser.Model.Dictionary;

/// <summary>
/// Whether a dictionary can be used.
/// </summary>
public enum DictionaryStatus
{
    /// <summary>
    /// The dictionary is not installed.
    /// </summary>
    Unavailable = 0,

    /// <summary>
    /// The dictionary is being prepared, which takes a little while after the server starts for the first time
    /// or with a new version of it.
    /// </summary>
    Loading = 1,

    /// <summary>
    /// The dictionary can be used.
    /// </summary>
    Ready = 2,

    /// <summary>
    /// The dictionary could not be prepared. The server log tells why.
    /// </summary>
    Failed = 3
}
