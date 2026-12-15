using System.Collections.Generic;
using System.Linq;
using Google.GenAI.Types;
using MediaBrowser.Model.Assistant;
using Xunit;

namespace Jellyfin.LanguageAssistant.Tests;

public class GeminiModelsTests
{
    private static readonly List<string> _chat = ["generateContent", "countTokens"];

    /// <summary>
    /// A list like the one Gemini gives, with the kinds of names it uses.
    /// </summary>
    private static readonly Model[] _list =
    [
        Chat("gemini-2.0-flash", "Gemini 2.0 Flash"),
        Chat("gemini-2.0-flash-001"),
        Chat("gemini-2.0-flash-lite"),
        Chat("gemini-2.5-flash", "Gemini 2.5 Flash"),
        Chat("gemini-2.5-flash-lite"),
        Chat("gemini-2.5-flash-preview-05-20"),
        Chat("gemini-2.5-pro"),
        Chat("gemini-3-pro-preview"),
        Chat("gemini-exp-1206"),
        Chat("gemini-flash-latest", "Gemini Flash Latest"),
        Chat("gemini-flash-lite-latest"),
        Chat("gemini-pro-latest"),
        Chat("gemma-3-27b-it"),
        Chat("gemini-2.5-flash-preview-tts"),
        Chat("gemini-2.5-flash-image"),
        new Model { Name = "models/text-embedding-004", SupportedActions = ["embedContent"] }
    ];

    [Fact]
    public void ToChatModels_RecommendsTheLatestFlashFirst()
    {
        var models = GeminiModels.ToChatModels(_list);

        var first = models[0];
        Assert.Equal("gemini-flash-latest", first.Id);
        Assert.True(first.IsRecommended);
        Assert.True(first.IsLatest);
        Assert.Equal(AssistantModelFamily.Flash, first.Family);
        Assert.Single(models, m => m.IsRecommended);
    }

    [Fact]
    public void ToChatModels_FeaturesTheLatestAndNewestStableOfEachKind()
    {
        var models = GeminiModels.ToChatModels(_list);

        Assert.Equal(
            ["gemini-flash-latest", "gemini-2.5-flash", "gemini-flash-lite-latest", "gemini-2.5-flash-lite", "gemini-pro-latest", "gemini-2.5-pro"],
            models.Where(m => m.IsFeatured).Select(m => m.Id));
    }

    [Fact]
    public void ToChatModels_KeepsTheRestForShowingAll()
    {
        var models = GeminiModels.ToChatModels(_list);

        Assert.Equal(13, models.Count);
        Assert.DoesNotContain(models, m => m.Id.Contains("tts", System.StringComparison.Ordinal) || m.Id.Contains("image", System.StringComparison.Ordinal));
        Assert.True(models.Single(m => m.Id == "gemini-3-pro-preview").IsPreview);
        Assert.False(models.Single(m => m.Id == "gemini-3-pro-preview").IsFeatured);
        Assert.Equal(AssistantModelFamily.Other, models[^1].Family);
    }

    [Fact]
    public void ToChatModels_WithoutTheLatestFlash_RecommendsTheNewestStableFlash()
    {
        var models = GeminiModels.ToChatModels([Chat("gemini-2.0-flash"), Chat("gemini-2.5-flash"), Chat("gemini-2.5-pro"), Chat("gemini-3-flash-preview")]);

        Assert.Equal("gemini-2.5-flash", Assert.Single(models, m => m.IsRecommended).Id);
        Assert.Equal("gemini-2.5-flash", models[0].Id);
    }

    [Fact]
    public void ToChatModels_KeepsGooglesNamesAndDetails()
    {
        var models = GeminiModels.ToChatModels(
        [
            new Model { Name = "models/gemini-2.5-pro", DisplayName = " Gemini 2.5 Pro ", Description = " Pro ", InputTokenLimit = 1000, SupportedActions = _chat },
            Chat("gemini-2.5-pro", "Duplicate"),
            new Model { Name = "models/no-actions" },
            new Model { Name = "gemma-3-27b-it", SupportedActions = _chat }
        ]);

        Assert.Equal(["gemini-2.5-pro", "gemma-3-27b-it"], models.Select(m => m.Id));
        Assert.Equal("Gemini 2.5 Pro", models[0].DisplayName);
        Assert.Equal("Pro", models[0].Description);
        Assert.Equal(1000, models[0].InputTokenLimit);
        Assert.Equal("gemma-3-27b-it", models[1].DisplayName);
    }

    [Theory]
    [InlineData("gemini-flash-latest", AssistantModelFamily.Flash)]
    [InlineData("gemini-2.5-flash", AssistantModelFamily.Flash)]
    [InlineData("gemini-2.5-flash-lite", AssistantModelFamily.Lite)]
    [InlineData("gemini-flash-lite-latest", AssistantModelFamily.Lite)]
    [InlineData("gemini-2.5-pro", AssistantModelFamily.Pro)]
    [InlineData("gemini-exp-1206", AssistantModelFamily.Other)]
    [InlineData("gemma-3-27b-it", AssistantModelFamily.Other)]
    [InlineData("learnlm-2.0-flash-experimental", AssistantModelFamily.Other)]
    public void GetFamily_ReadsTheKindFromTheName(string id, AssistantModelFamily family)
        => Assert.Equal(family, GeminiModels.GetFamily(id));

    [Theory]
    [InlineData("gemini-2.5-flash-preview-05-20", true)]
    [InlineData("gemini-3-pro-preview", true)]
    [InlineData("gemini-exp-1206", true)]
    [InlineData("gemini-2.0-flash-exp", true)]
    [InlineData("gemini-2.5-flash", false)]
    [InlineData("gemini-2.0-flash-001", false)]
    [InlineData("gemini-flash-latest", false)]
    public void IsPreview_FindsPreviewsAndExperiments(string id, bool isPreview)
        => Assert.Equal(isPreview, GeminiModels.IsPreview(id));

    [Theory]
    [InlineData("gemini-2.5-flash", 2.5)]
    [InlineData("gemini-3-pro-preview", 3)]
    [InlineData("gemini-flash-latest", 0)]
    public void GetVersion_ReadsTheVersion(string id, decimal version)
        => Assert.Equal(version, GeminiModels.GetVersion(id));

    [Theory]
    [InlineData("models/gemini-flash-latest", "gemini-flash-latest")]
    [InlineData("gemini-flash-latest", "gemini-flash-latest")]
    public void ToId_RemovesThePrefix(string name, string id)
        => Assert.Equal(id, GeminiModels.ToId(name));

    private static Model Chat(string id, string? displayName = null) => new() { Name = "models/" + id, DisplayName = displayName, SupportedActions = _chat };
}
