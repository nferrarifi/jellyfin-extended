#pragma warning disable CS1591

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using MediaBrowser.Model.Entities;

namespace MediaBrowser.Model.Providers
{
    public class RemoteSearchResult : IHasProviderIds
    {
        public RemoteSearchResult()
        {
            ProviderIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Artists = Array.Empty<RemoteSearchResult>();
        }

        /// <summary>
        /// Gets or sets the name.
        /// </summary>
        /// <value>The name.</value>
        public string? Name { get; set; }

        /// <summary>
        /// Gets or sets additional titles that the catalog associates with the same series.
        /// </summary>
        [JsonIgnore]
        public IReadOnlyList<string> AlternateSeriesTitles { get; set; } = Array.Empty<string>();

        /// <summary>
        /// Gets or sets a value indicating whether the catalog confirms that the only regular season is season one.
        /// </summary>
        [JsonIgnore]
        public bool HasOnlySeasonOne { get; set; }

        /// <summary>
        /// Gets or sets how many episodes the catalog lists in season one, when it is known.
        /// </summary>
        [JsonIgnore]
        public int? FirstSeasonEpisodeCount { get; set; }

        /// <summary>
        /// Gets or sets the countries the catalog lists as the origin of the title, as ISO 3166 codes.
        /// </summary>
        public string[]? OriginCountries { get; set; }

        /// <summary>
        /// Gets or sets the language the title was originally made in, as an ISO 639 code.
        /// </summary>
        public string? OriginalLanguage { get; set; }

        /// <summary>
        /// Gets or sets how many episodes the catalog lists in each season, by season number, when it is known.
        /// </summary>
        public Dictionary<int, int>? SeasonEpisodeCounts { get; set; }

        /// <summary>
        /// Gets or sets the provider ids.
        /// </summary>
        /// <value>The provider ids.</value>
        public Dictionary<string, string> ProviderIds { get; set; }

        /// <summary>
        /// Gets or sets the year.
        /// </summary>
        /// <value>The year.</value>
        public int? ProductionYear { get; set; }

        public int? IndexNumber { get; set; }

        public int? IndexNumberEnd { get; set; }

        public int? ParentIndexNumber { get; set; }

        public DateTime? PremiereDate { get; set; }

        public string? ImageUrl { get; set; }

        public string? SearchProviderName { get; set; }

        public string? Overview { get; set; }

        public RemoteSearchResult? AlbumArtist { get; set; }

        public RemoteSearchResult[] Artists { get; set; }
    }
}
