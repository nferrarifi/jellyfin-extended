using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Microsoft.Extensions.AI;
using AssistantLineContextDto = MediaBrowser.Model.Assistant.AssistantLineContextDto;

namespace Jellyfin.LanguageAssistant;

/// <summary>
/// Writes what is sent to the model: the instructions, with what is being watched, and the conversation, each
/// question with the subtitle line it is about.
/// </summary>
internal static class AssistantPrompt
{
    /// <summary>
    /// How many lines before and after a subtitle line are sent with it.
    /// </summary>
    public const int LinesAround = 2;

    /// <summary>
    /// The most earlier messages sent with a question, so long conversations stay within the model's limits.
    /// </summary>
    public const int MaxHistoryMessages = 40;

    private const string Instructions =
        """
        You are a Japanese language tutor. The user is watching a video in Japanese with subtitles and is learning the language.
        Answer their questions about what is said: translations, vocabulary, grammar, conjugations, nuance, tone, and cultural references.
        When a question is about a subtitle line, focus on that line. The lines around it are only there as context.
        Give the reading of kanji in hiragana where it helps, and explain how a translation was reached, not only the result.
        Be clear and concise. Answer in the language the user writes in.
        """;

    /// <summary>
    /// Writes the instructions, with what is being watched.
    /// </summary>
    /// <param name="item">The video.</param>
    /// <returns>The instructions.</returns>
    public static string BuildInstructions(AssistantItemInfo item)
    {
        ArgumentNullException.ThrowIfNull(item);

        var builder = new StringBuilder(Instructions);
        builder.AppendLine();
        builder.AppendLine();
        builder.Append("The user is watching ").Append(DescribeItem(item)).Append('.');
        return builder.ToString();
    }

    /// <summary>
    /// Describes the video, such as <c>episode 3 of season 1 of the series "X", titled "Y"</c>.
    /// </summary>
    /// <param name="item">The video.</param>
    /// <returns>The description.</returns>
    public static string DescribeItem(AssistantItemInfo item)
    {
        ArgumentNullException.ThrowIfNull(item);

        var parts = new List<string>();
        if (item.SeriesName is not null)
        {
            var episode = item.EpisodeNumber switch
            {
                int start when item.EpisodeNumberEnd is int end && end > start => string.Create(CultureInfo.InvariantCulture, $"episodes {start}-{end}"),
                int number => string.Create(CultureInfo.InvariantCulture, $"episode {number}"),
                _ => "an episode"
            };
            parts.Add(item.SeasonNumber is int season ?
                string.Create(CultureInfo.InvariantCulture, $"{episode} of season {season} of the series \"{item.SeriesName}\"") :
                $"{episode} of the series \"{item.SeriesName}\"");
            if (!string.IsNullOrWhiteSpace(item.Name))
            {
                parts.Add($"titled \"{item.Name}\"");
            }
        }
        else
        {
            parts.Add(string.IsNullOrWhiteSpace(item.Name) ? "a video" : $"\"{item.Name}\"");
            if (item.ProductionYear is int year)
            {
                parts.Add(string.Create(CultureInfo.InvariantCulture, $"from {year}"));
            }
        }

        return string.Join(", ", parts);
    }

    /// <summary>
    /// Keeps the lines nearest to the subtitle line: the last ones before it and the first ones after it.
    /// </summary>
    /// <param name="line">The line, as it was sent.</param>
    /// <returns>The line to save, or <c>null</c> when there is none.</returns>
    public static AssistantLineContextDto? TrimLine(AssistantLineContextDto? line)
    {
        if (line is null || string.IsNullOrWhiteSpace(line.Text))
        {
            return null;
        }

        static string[] Clean(IEnumerable<string>? lines) => (lines ?? []).Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l.Trim()).ToArray();

        var before = Clean(line.Before);
        var after = Clean(line.After);
        return new AssistantLineContextDto
        {
            Text = line.Text.Trim(),
            Before = before.Skip(Math.Max(0, before.Length - LinesAround)).ToArray(),
            After = after.Take(LinesAround).ToArray()
        };
    }

    /// <summary>
    /// Writes a question as the model sees it, with the subtitle line it is about.
    /// </summary>
    /// <param name="text">The question.</param>
    /// <param name="line">The line, if any.</param>
    /// <returns>The text to send.</returns>
    public static string FormatQuestion(string text, AssistantLineContextDto? line)
    {
        if (line is null)
        {
            return text;
        }

        var builder = new StringBuilder();
        builder.Append("Subtitle line: ").AppendLine(Quote(line.Text));
        if (line.Before.Count > 0)
        {
            builder.Append("Lines before it: ").AppendLine(string.Join(" / ", line.Before.Select(Quote)));
        }

        if (line.After.Count > 0)
        {
            builder.Append("Lines after it: ").AppendLine(string.Join(" / ", line.After.Select(Quote)));
        }

        builder.AppendLine();
        builder.Append("Question: ").Append(text);
        return builder.ToString();
    }

    /// <summary>
    /// Writes the conversation for the model: the instructions, the latest earlier messages and the new question.
    /// Messages in a row from the same side, such as a question whose answer was deleted, are joined, since the
    /// model expects questions and answers to take turns.
    /// </summary>
    /// <param name="instructions">The instructions.</param>
    /// <param name="history">The earlier messages, oldest first.</param>
    /// <param name="question">The new question, as the model sees it.</param>
    /// <returns>The messages to send.</returns>
    public static List<ChatMessage> BuildMessages(string instructions, IEnumerable<(AssistantMessageRole Role, string Text)> history, string question)
    {
        var messages = new List<ChatMessage> { new(ChatRole.System, instructions) };
        foreach (var (role, text) in history.Append((AssistantMessageRole.Request, question)))
        {
            var chatRole = role == AssistantMessageRole.Request ? ChatRole.User : ChatRole.Assistant;
            if (messages.Count > 1 && messages[^1].Role == chatRole)
            {
                messages[^1] = new ChatMessage(chatRole, messages[^1].Text + "\n\n" + text);
            }
            else
            {
                messages.Add(new ChatMessage(chatRole, text));
            }
        }

        // The conversation has to start with a question
        if (messages.Count > 1 && messages[1].Role == ChatRole.Assistant)
        {
            messages.RemoveAt(1);
        }

        return messages;
    }

    /// <summary>
    /// Writes a saved message as the model sees it.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="line">The line it is about, if any.</param>
    /// <returns>The role and the text.</returns>
    public static (AssistantMessageRole Role, string Text) ToHistory(AssistantMessage message, AssistantLineContextDto? line)
    {
        ArgumentNullException.ThrowIfNull(message);
        return (message.Role, message.Role == AssistantMessageRole.Request ? FormatQuestion(message.Text, line) : message.Text);
    }

    private static string Quote(string line) => "「" + line.ReplaceLineEndings(" ") + "」";
}
