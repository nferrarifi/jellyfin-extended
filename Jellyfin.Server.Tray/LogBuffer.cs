using System.Collections.Generic;
using System.Threading;

namespace Jellyfin.Server.Tray;

/// <summary>
/// Keeps the most recent log lines. It can be used from several threads.
/// </summary>
internal sealed class LogBuffer
{
    private readonly Lock _lock = new();
    private readonly Queue<string> _lines = new();
    private readonly int _capacity;
    private int _unread;

    /// <summary>
    /// Initializes a new instance of the <see cref="LogBuffer"/> class.
    /// </summary>
    /// <param name="capacity">The most lines to keep.</param>
    public LogBuffer(int capacity)
    {
        _capacity = capacity;
    }

    /// <summary>
    /// Adds a line, dropping the oldest one when there are too many.
    /// </summary>
    /// <param name="line">The line.</param>
    public void Add(string line)
    {
        lock (_lock)
        {
            _lines.Enqueue(line);
            if (_lines.Count > _capacity)
            {
                _lines.Dequeue();
            }

            if (_unread < _lines.Count)
            {
                _unread++;
            }
        }
    }

    /// <summary>
    /// Gets every line that is kept, and marks them as read.
    /// </summary>
    /// <returns>The lines, oldest first.</returns>
    public string[] ReadAll()
    {
        lock (_lock)
        {
            _unread = 0;
            return _lines.ToArray();
        }
    }

    /// <summary>
    /// Gets the lines added since the last read, and marks them as read.
    /// </summary>
    /// <returns>The lines, oldest first.</returns>
    public string[] ReadNew()
    {
        lock (_lock)
        {
            if (_unread == 0)
            {
                return [];
            }

            var result = _lines.ToArray()[^_unread..];
            _unread = 0;
            return result;
        }
    }
}
