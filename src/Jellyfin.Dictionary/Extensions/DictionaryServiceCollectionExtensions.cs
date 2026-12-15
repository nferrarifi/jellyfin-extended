using Jellyfin.Dictionary.Japanese;
using MediaBrowser.Controller.Dictionary;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Dictionary.Extensions;

/// <summary>
/// Dictionary extensions for <see cref="IServiceCollection"/>.
/// </summary>
public static class DictionaryServiceCollectionExtensions
{
    /// <summary>
    /// Adds the dictionaries to the <see cref="IServiceCollection"/>, and prepares them once the server has started.
    /// </summary>
    /// <param name="services">The <see cref="IServiceCollection"/> to add services to.</param>
    public static void AddDictionaryServices(this IServiceCollection services)
    {
        services.AddSingleton<JapaneseDictionary>();
        services.AddSingleton<IJapaneseDictionary>(s => s.GetRequiredService<JapaneseDictionary>());
        services.AddHostedService<JapaneseDictionaryLoader>();
    }
}
