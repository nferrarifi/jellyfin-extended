using System.Net;
using System.Net.Http;
using MediaBrowser.Controller.Assistant;
using Xunit;

namespace Jellyfin.LanguageAssistant.Tests;

public class AssistantErrorsTests
{
    [Theory]
    [InlineData(429, AssistantErrorKind.QuotaExceeded)]
    [InlineData(400, AssistantErrorKind.Rejected)]
    [InlineData(401, AssistantErrorKind.Rejected)]
    [InlineData(403, AssistantErrorKind.Rejected)]
    [InlineData(404, AssistantErrorKind.Rejected)]
    [InlineData(500, AssistantErrorKind.Unavailable)]
    [InlineData(503, AssistantErrorKind.Unavailable)]
    [InlineData(null, AssistantErrorKind.Unavailable)]
    public void FromProvider_GivesTheKindOfError(int? status, AssistantErrorKind kind)
    {
        var exception = new HttpRequestException("API key not valid.", null, status is null ? null : (HttpStatusCode)status);

        var error = AssistantErrors.FromProvider(exception, AssistantErrors.GetStatusCode(exception));

        Assert.Equal(kind, error.Kind);
        Assert.Same(exception, error.InnerException);
    }

    [Theory]
    [InlineData(500, true)]
    [InlineData(502, true)]
    [InlineData(503, true)]
    [InlineData(504, true)]
    [InlineData(429, false)]
    [InlineData(400, false)]
    [InlineData(null, false)]
    public void IsTemporary_OnlyForServerFailures(int? status, bool isTemporary)
        => Assert.Equal(isTemporary, AssistantErrors.IsTemporary(status));

    [Fact]
    public void FromProvider_HighDemand_SaysGeminiIsBusy()
    {
        var error = AssistantErrors.FromProvider(new HttpRequestException("High demand", null, HttpStatusCode.ServiceUnavailable), 503);

        Assert.Contains("busy", error.Message, System.StringComparison.Ordinal);
    }

    [Fact]
    public void FromProvider_Rejected_SaysWhatGeminiSaid()
    {
        var exception = new HttpRequestException("API key not valid.", null, HttpStatusCode.BadRequest);

        Assert.EndsWith("API key not valid.", AssistantErrors.FromProvider(exception, 400).Message, System.StringComparison.Ordinal);
    }
}
