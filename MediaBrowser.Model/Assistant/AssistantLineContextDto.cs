using System;
using System.Collections.Generic;

namespace MediaBrowser.Model.Assistant;

/// <summary>
/// A subtitle line a question is about, with some of the lines around it.
/// </summary>
public class AssistantLineContextDto
{
    /// <summary>
    /// Gets or sets the line.
    /// </summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the lines just before it, in order. Only the last two are used.
    /// </summary>
    public IReadOnlyList<string> Before { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Gets or sets the lines just after it, in order. Only the first two are used.
    /// </summary>
    public IReadOnlyList<string> After { get; set; } = Array.Empty<string>();
}
