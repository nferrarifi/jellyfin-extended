using System;
using System.Net;
using System.Net.Http;
using MediaBrowser.Controller.Assistant;

namespace Jellyfin.LanguageAssistant;

/// <summary>
/// Turns the provider's errors into <see cref="AssistantException"/>s that say what went wrong.
/// </summary>
internal static class AssistantErrors
{
    /// <summary>
    /// Translates an error from the provider.
    /// </summary>
    /// <param name="exception">The error.</param>
    /// <param name="statusCode">The HTTP status the provider answered with, if known.</param>
    /// <returns>The error to report.</returns>
    public static AssistantException FromProvider(Exception exception, int? statusCode)
    {
        ArgumentNullException.ThrowIfNull(exception);

        return statusCode switch
        {
            (int)HttpStatusCode.TooManyRequests => new AssistantException(
                AssistantErrorKind.QuotaExceeded,
                "Gemini says the API key has used up its quota, or is being used too often. Try again later.",
                exception),
            (int)HttpStatusCode.BadRequest or (int)HttpStatusCode.Unauthorized or (int)HttpStatusCode.Forbidden or (int)HttpStatusCode.NotFound => new AssistantException(
                AssistantErrorKind.Rejected,
                "Gemini refused the request. Check the API key and the model in the assistant's settings. Gemini said: " + exception.Message,
                exception),
            (int)HttpStatusCode.ServiceUnavailable => new AssistantException(
                AssistantErrorKind.Unavailable,
                "Gemini is busy right now, as the model is in high demand. This is usually brief: try again in a moment, or choose another model in the AI assistant's settings.",
                exception),
            >= 500 => new AssistantException(
                AssistantErrorKind.Unavailable,
                "Gemini failed to answer. Try again in a moment.",
                exception),
            _ => new AssistantException(
                AssistantErrorKind.Unavailable,
                "Gemini could not be reached. Check the server's internet connection, then try again.",
                exception)
        };
    }

    /// <summary>
    /// Gets whether an error from the provider is likely to pass, such as when the model is in high demand,
    /// so asking again soon can work.
    /// </summary>
    /// <param name="statusCode">The HTTP status the provider answered with, if known.</param>
    /// <returns>Whether to ask again.</returns>
    public static bool IsTemporary(int? statusCode)
        => statusCode is (int)HttpStatusCode.InternalServerError
            or (int)HttpStatusCode.BadGateway
            or (int)HttpStatusCode.ServiceUnavailable
            or (int)HttpStatusCode.GatewayTimeout;

    /// <summary>
    /// Gets the HTTP status of an error from the provider, if it has one.
    /// </summary>
    /// <param name="exception">The error.</param>
    /// <returns>The status, or <c>null</c>.</returns>
    public static int? GetStatusCode(HttpRequestException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        return exception is Google.GenAI.ApiException apiException ? apiException.StatusCode : (int?)exception.StatusCode;
    }
}
