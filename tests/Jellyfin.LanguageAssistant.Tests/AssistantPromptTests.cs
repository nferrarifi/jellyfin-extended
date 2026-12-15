using System;
using Jellyfin.Database.Implementations.Enums;
using Microsoft.Extensions.AI;
using Xunit;
using AssistantLineContextDto = MediaBrowser.Model.Assistant.AssistantLineContextDto;

namespace Jellyfin.LanguageAssistant.Tests;

public class AssistantPromptTests
{
    private static AssistantItemInfo Episode(int? season, int? episode, int? episodeEnd = null)
        => new(Guid.NewGuid(), "The Beginning", Guid.NewGuid(), "Some Show", Guid.NewGuid(), season, episode, episodeEnd, 2020);

    [Fact]
    public void DescribeItem_Episode_GivesSeriesSeasonAndEpisode()
    {
        Assert.Equal(
            "episode 3 of season 1 of the series \"Some Show\", titled \"The Beginning\"",
            AssistantPrompt.DescribeItem(Episode(1, 3)));
    }

    [Fact]
    public void DescribeItem_SeveralEpisodesInOneFile_GivesTheirRange()
    {
        Assert.StartsWith("episodes 3-4 of season 2", AssistantPrompt.DescribeItem(Episode(2, 3, 4)), StringComparison.Ordinal);
    }

    [Fact]
    public void DescribeItem_EpisodeWithoutNumbers_StillGivesTheSeries()
    {
        Assert.StartsWith("an episode of the series \"Some Show\"", AssistantPrompt.DescribeItem(Episode(null, null)), StringComparison.Ordinal);
    }

    [Fact]
    public void DescribeItem_Movie_GivesTitleAndYear()
    {
        var movie = new AssistantItemInfo(Guid.NewGuid(), "A Film", null, null, null, null, null, null, 1999);

        Assert.Equal("\"A Film\", from 1999", AssistantPrompt.DescribeItem(movie));
    }

    [Fact]
    public void BuildInstructions_SaysWhatIsWatched()
    {
        var instructions = AssistantPrompt.BuildInstructions(Episode(1, 3));

        Assert.Contains("Japanese", instructions, StringComparison.Ordinal);
        Assert.EndsWith("The user is watching episode 3 of season 1 of the series \"Some Show\", titled \"The Beginning\".", instructions, StringComparison.Ordinal);
    }

    [Fact]
    public void TrimLine_KeepsTheTwoNearestLinesOnEachSide()
    {
        var line = AssistantPrompt.TrimLine(new AssistantLineContextDto
        {
            Text = " 今日は ",
            Before = ["一", "二", " ", "三", "四"],
            After = ["五", "六", "七"]
        });

        Assert.NotNull(line);
        Assert.Equal("今日は", line.Text);
        Assert.Equal(["三", "四"], line.Before);
        Assert.Equal(["五", "六"], line.After);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void TrimLine_NoLine_GivesNone(string? text)
    {
        Assert.Null(AssistantPrompt.TrimLine(text is null ? null : new AssistantLineContextDto { Text = text }));
    }

    [Fact]
    public void FormatQuestion_WithLine_QuotesItAndTheLinesAround()
    {
        var text = AssistantPrompt.FormatQuestion(
            "What does it mean?",
            new AssistantLineContextDto { Text = "行くぞ\n早く", Before = ["待って"], After = ["うん", "はい"] });

        Assert.Equal(
            "Subtitle line: 「行くぞ 早く」\nLines before it: 「待って」\nLines after it: 「うん」 / 「はい」\n\nQuestion: What does it mean?",
            text.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void FormatQuestion_WithoutLine_IsTheQuestion()
    {
        Assert.Equal("Why?", AssistantPrompt.FormatQuestion("Why?", null));
    }

    [Fact]
    public void BuildMessages_PutsInstructionsFirstAndTheQuestionLast()
    {
        var messages = AssistantPrompt.BuildMessages(
            "Instructions",
            [(AssistantMessageRole.Request, "Q1"), (AssistantMessageRole.Response, "A1")],
            "Q2");

        Assert.Equal([ChatRole.System, ChatRole.User, ChatRole.Assistant, ChatRole.User], messages.ConvertAll(m => m.Role));
        Assert.Equal(["Instructions", "Q1", "A1", "Q2"], messages.ConvertAll(m => m.Text));
    }

    [Fact]
    public void BuildMessages_JoinsMessagesInARowAndStartsWithAQuestion()
    {
        // The first question was cut off by the history limit, and an answer was deleted
        var messages = AssistantPrompt.BuildMessages(
            "Instructions",
            [(AssistantMessageRole.Response, "A0"), (AssistantMessageRole.Request, "Q1"), (AssistantMessageRole.Request, "Q2")],
            "Q3");

        Assert.Equal([ChatRole.System, ChatRole.User], messages.ConvertAll(m => m.Role));
        Assert.Equal("Q1\n\nQ2\n\nQ3", messages[1].Text);
    }
}
