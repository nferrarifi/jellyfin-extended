namespace MediaBrowser.Controller.Assistant;

/// <summary>
/// Why the language assistant could not answer.
/// </summary>
public enum AssistantErrorKind
{
    /// <summary>
    /// The assistant is turned off, or has no API key.
    /// </summary>
    NotConfigured,

    /// <summary>
    /// The provider refused the request, such as for a wrong API key or an unknown model.
    /// </summary>
    Rejected,

    /// <summary>
    /// The API key has used up its quota, or is asking too often.
    /// </summary>
    QuotaExceeded,

    /// <summary>
    /// The provider would not answer this question, such as for safety reasons.
    /// </summary>
    Blocked,

    /// <summary>
    /// The provider could not be reached, failed, or took too long.
    /// </summary>
    Unavailable
}
