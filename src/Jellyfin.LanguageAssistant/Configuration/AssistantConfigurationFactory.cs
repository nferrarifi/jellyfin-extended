using System.Collections.Generic;
using MediaBrowser.Common.Configuration;

namespace Jellyfin.LanguageAssistant.Configuration;

/// <summary>
/// <see cref="IConfigurationFactory" /> implementation for <see cref="AssistantOptions" />.
/// </summary>
public class AssistantConfigurationFactory : IConfigurationFactory
{
    /// <summary>
    /// The key of the assistant's settings.
    /// </summary>
    public const string Key = "assistant";

    /// <inheritdoc />
    public IEnumerable<ConfigurationStore> GetConfigurations()
    {
        return new[]
        {
            new ConfigurationStore
            {
                ConfigurationType = typeof(AssistantOptions),
                Key = Key
            }
        };
    }
}
