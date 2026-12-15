using System;
using MediaBrowser.Controller.Assistant;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Jellyfin.LanguageAssistant.Extensions;

/// <summary>
/// Adds the language assistant's services.
/// </summary>
public static class LanguageAssistantServiceCollectionExtensions
{
    /// <summary>
    /// Adds the language assistant's services.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static void AddLanguageAssistantServices(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IAssistantChatClientFactory, GeminiChatClientFactory>();
        services.AddSingleton<ILanguageAssistant, GeminiLanguageAssistant>();
    }
}
