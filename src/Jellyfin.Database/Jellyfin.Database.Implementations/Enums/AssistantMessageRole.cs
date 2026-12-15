namespace Jellyfin.Database.Implementations.Enums;

/// <summary>
/// Who wrote a message of a conversation with the language assistant.
/// </summary>
public enum AssistantMessageRole
{
    /// <summary>
    /// A question from the user.
    /// </summary>
    Request = 0,

    /// <summary>
    /// The assistant's answer.
    /// </summary>
    Response = 1
}
