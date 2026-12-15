using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Google.GenAI.Types;
using MediaBrowser.Model.Assistant;

namespace Jellyfin.LanguageAssistant;

/// <summary>
/// Picks, from the models Gemini lists, those that can hold a text conversation, and labels them, so the
/// settings can show a short list with a recommendation. The labels come from Google's naming, such as
/// <c>gemini-2.5-flash-lite</c> or <c>gemini-flash-latest</c>, so new versions are labelled without changes here.
/// </summary>
internal static partial class GeminiModels
{
    /// <summary>
    /// The model recommended for the assistant, which always points at Google's current Flash model.
    /// </summary>
    public const string RecommendedModel = "gemini-flash-latest";

    private const string ModelPrefix = "models/";
    private const string LatestSuffix = "-latest";

    /// <summary>
    /// Words in a model's id that mark it as made for something other than text chat, such as speech or images.
    /// </summary>
    private static readonly string[] _notForChat = ["tts", "image", "audio", "embedding", "imagen", "veo", "aqa", "robotics", "computer-use"];

    /// <summary>
    /// Words in a model's id that mark it as a preview or an experiment.
    /// </summary>
    private static readonly string[] _previewWords = ["preview", "exp", "experimental"];

    /// <summary>
    /// Keeps the models that can chat, labels them, and sorts them: the recommended one first, then by kind,
    /// with the newest first.
    /// </summary>
    /// <param name="models">The models Gemini lists.</param>
    /// <returns>The models for the assistant.</returns>
    public static IReadOnlyList<AssistantModelDto> ToChatModels(IEnumerable<Model> models)
    {
        var chatModels = models
            .Where(m => !string.IsNullOrEmpty(m.Name)
                && m.SupportedActions?.Contains("generateContent", StringComparer.Ordinal) == true)
            .Select(m => (Id: ToId(m.Name!), Model: m))
            .Where(m => !_notForChat.Any(word => m.Id.Contains(word, StringComparison.OrdinalIgnoreCase)))
            .DistinctBy(m => m.Id, StringComparer.Ordinal)
            .Select(m => ToDto(m.Id, m.Model))
            .ToList();

        MarkFeatured(chatModels);

        return chatModels
            .OrderByDescending(m => m.IsRecommended)
            .ThenBy(m => m.Family)
            .ThenByDescending(m => m.IsFeatured)
            .ThenByDescending(m => m.IsLatest)
            .ThenBy(m => m.IsPreview)
            .ThenByDescending(m => GetVersion(m.Id))
            .ThenBy(m => m.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(m => m.Id, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Turns a model's resource name, such as <c>models/gemini-flash-latest</c>, into its id.
    /// </summary>
    /// <param name="name">The resource name.</param>
    /// <returns>The id.</returns>
    public static string ToId(string name)
        => name.StartsWith(ModelPrefix, StringComparison.Ordinal) ? name[ModelPrefix.Length..] : name;

    /// <summary>
    /// Finds the kind of a model from its id.
    /// </summary>
    /// <param name="id">The model's id.</param>
    /// <returns>The kind.</returns>
    public static AssistantModelFamily GetFamily(string id)
    {
        if (!id.StartsWith("gemini-", StringComparison.OrdinalIgnoreCase))
        {
            return AssistantModelFamily.Other;
        }

        var words = GetWords(id);
        if (words.Contains("lite") && words.Contains("flash"))
        {
            return AssistantModelFamily.Lite;
        }

        if (words.Contains("flash"))
        {
            return AssistantModelFamily.Flash;
        }

        return words.Contains("pro") ? AssistantModelFamily.Pro : AssistantModelFamily.Other;
    }

    /// <summary>
    /// Finds whether a model is a preview or an experiment: named so, or with a date in its id, such as
    /// <c>gemini-2.5-flash-preview-05-20</c> or <c>gemini-exp-1206</c>.
    /// </summary>
    /// <param name="id">The model's id.</param>
    /// <returns>Whether it is a preview.</returns>
    public static bool IsPreview(string id)
    {
        var words = GetWords(id);
        return _previewWords.Any(words.Contains) || DateRegex().IsMatch(id);
    }

    /// <summary>
    /// Finds whether a model is a fixed snapshot of another, such as <c>gemini-2.0-flash-001</c>, which is
    /// the same as <c>gemini-2.0-flash</c>.
    /// </summary>
    /// <param name="id">The model's id.</param>
    /// <returns>Whether it is a snapshot.</returns>
    public static bool IsSnapshot(string id) => SnapshotRegex().IsMatch(id);

    /// <summary>
    /// Gets a model's version, such as 2.5 for <c>gemini-2.5-flash</c>, or 0 when it has none.
    /// </summary>
    /// <param name="id">The model's id.</param>
    /// <returns>The version.</returns>
    public static decimal GetVersion(string id)
    {
        var match = VersionRegex().Match(id);
        return match.Success && decimal.TryParse(match.Groups[1].Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var version)
            ? version
            : 0;
    }

    private static HashSet<string> GetWords(string id)
        => id.ToLowerInvariant().Split('-', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);

    private static AssistantModelDto ToDto(string id, Model model) => new()
    {
        Id = id,
        DisplayName = string.IsNullOrWhiteSpace(model.DisplayName) ? id : model.DisplayName.Trim(),
        Description = string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim(),
        InputTokenLimit = model.InputTokenLimit,
        Family = GetFamily(id),
        IsLatest = id.EndsWith(LatestSuffix, StringComparison.OrdinalIgnoreCase),
        IsPreview = IsPreview(id)
    };

    /// <summary>
    /// Marks the short list: for each kind but other models, the one that keeps up to date and the newest
    /// stable version. Marks the recommended model, or else the newest Flash model in the short list.
    /// </summary>
    private static void MarkFeatured(List<AssistantModelDto> models)
    {
        foreach (var family in models.Select(m => m.Family).Where(f => f != AssistantModelFamily.Other).Distinct())
        {
            var ofFamily = models.Where(m => m.Family == family && !m.IsPreview).ToList();

            var latest = ofFamily.FirstOrDefault(m => m.IsLatest);
            if (latest is not null)
            {
                latest.IsFeatured = true;
            }

            var newest = ofFamily
                .Where(m => !m.IsLatest && !IsSnapshot(m.Id))
                .OrderByDescending(m => GetVersion(m.Id))
                .FirstOrDefault();
            if (newest is not null)
            {
                newest.IsFeatured = true;
            }
        }

        var recommended = models.FirstOrDefault(m => string.Equals(m.Id, RecommendedModel, StringComparison.Ordinal))
            ?? models.Where(m => m.Family == AssistantModelFamily.Flash && m.IsFeatured).OrderByDescending(m => GetVersion(m.Id)).FirstOrDefault();
        if (recommended is not null)
        {
            recommended.IsRecommended = true;
            recommended.IsFeatured = true;
        }
    }

    [GeneratedRegex(@"-(\d{2}-\d{2}|\d{4})(-|$)")]
    private static partial Regex DateRegex();

    [GeneratedRegex(@"-\d{3}$")]
    private static partial Regex SnapshotRegex();

    [GeneratedRegex(@"^gemini-(\d+(?:\.\d+)?)-")]
    private static partial Regex VersionRegex();
}
