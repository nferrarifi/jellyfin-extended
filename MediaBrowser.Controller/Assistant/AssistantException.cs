using System;

namespace MediaBrowser.Controller.Assistant;

/// <summary>
/// The language assistant could not answer. Nothing was saved.
/// </summary>
public class AssistantException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AssistantException"/> class.
    /// </summary>
    public AssistantException()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AssistantException"/> class.
    /// </summary>
    /// <param name="message">The message.</param>
    public AssistantException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AssistantException"/> class.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The exception that caused it.</param>
    public AssistantException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AssistantException"/> class.
    /// </summary>
    /// <param name="kind">Why the assistant could not answer.</param>
    /// <param name="message">The message, which can be shown to the user.</param>
    /// <param name="innerException">The exception that caused it, if any.</param>
    public AssistantException(AssistantErrorKind kind, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Kind = kind;
    }

    /// <summary>
    /// Gets why the assistant could not answer.
    /// </summary>
    public AssistantErrorKind Kind { get; } = AssistantErrorKind.Unavailable;
}
