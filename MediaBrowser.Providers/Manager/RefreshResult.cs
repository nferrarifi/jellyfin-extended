#pragma warning disable CS1591

using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;

namespace MediaBrowser.Providers.Manager
{
    public class RefreshResult
    {
        public ItemUpdateType UpdateType { get; set; }

        public string? ErrorMessage { get; set; }

        public int Failures { get; set; }

        /// <summary>
        /// Gets or sets what a lookup found when it could not tell several catalog entries apart.
        /// </summary>
        public MatchAmbiguity? MatchAmbiguity { get; set; }
    }
}
