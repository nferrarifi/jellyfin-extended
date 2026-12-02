namespace MediaBrowser.Controller.Providers
{
    /// <summary>
    /// The lookup info for series.
    /// </summary>
    public class SeriesInfo : ItemLookupInfo
    {
        /// <summary>
        /// Gets or sets the canned display order group.
        /// </summary>
        public string? DisplayOrder { get; set; }

        /// <summary>
        /// Gets or sets the series title parsed from the episodes of a flat folder. When set, providers can use it
        /// alongside the folder title and return alternate titles and season information for identification.
        /// </summary>
        public string? EpisodeSeriesName { get; set; }
    }
}
