using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;

namespace Jellyfin.Dictionary.Japanese;

/// <summary>
/// Prepares the Japanese dictionary in the background once the server has started, so it does not hold up startup.
/// </summary>
public sealed class JapaneseDictionaryLoader : BackgroundService
{
    private readonly JapaneseDictionary _dictionary;

    /// <summary>
    /// Initializes a new instance of the <see cref="JapaneseDictionaryLoader"/> class.
    /// </summary>
    /// <param name="dictionary">The dictionary.</param>
    public JapaneseDictionaryLoader(JapaneseDictionary dictionary)
    {
        _dictionary = dictionary;
    }

    /// <inheritdoc />
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
        => Task.Run(() => _dictionary.Load(stoppingToken), stoppingToken);
}
